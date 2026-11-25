using System;
using System.IO;
using Enf.OcsFFT.Core;

// Synthetic Core and source-extracted handlers with fake controls only.
// NOT WPF/SciChart, a Windows build, a board or a full self-test.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--oracle") return ZoomRangeOracle.Run();
        if (args.Length != 0) { Console.Error.WriteLine("Usage: FileZoomProbe [--oracle]"); return 2; }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-file-zoom-" + Guid.NewGuid().ToString("N"));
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
            int[] corePins = new int[8];
            SelfTestResult result = SelfTest.RunAll(delegate(string line)
            {
                for (int i = 0; i < corePins.Length; i++)
                    if (line.StartsWith("  [PASS] CAP-D" + (70 + i) + ":", StringComparison.Ordinal)) corePins[i]++;
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Capture & session");
            int[] coreMinimum = { 9, 18, 0, 0, 0, 0, 0, 0 };
            int[] fakeMinimum = { 0, 0, 7, 6, 5, 4, 12, 8 };
            int fakePassed = 0, fakeFailed = 0;
            if (result.Failed == 0) fakePassed = LazyCaptureProbe.ScopeChecks.RunZoomCases(scratch, out fakeFailed);
            else Console.WriteLine("Fake Scope skipped because the Capture section failed.");
            bool ok = result.Failed == 0 && fakeFailed == 0;
            for (int i = 0; i < corePins.Length; i++)
            {
                int fake = LazyCaptureProbe.ScopeChecks.ZoomPins[i];
                bool group = corePins[i] >= coreMinimum[i] && fake >= fakeMinimum[i];
                Console.WriteLine("CAP-D{0}: Core {1}/{2}, fake {3}/{4} {5}", 70 + i,
                    corePins[i], coreMinimum[i], fake, fakeMinimum[i], group ? "PASS" : "FAIL");
                ok &= group;
            }
            Console.WriteLine("Capture section: {0} passed / {1} failed; {2} other cases skipped.",
                result.Passed, result.Failed, result.SkippedCases);
            Console.WriteLine("Fake Scope: {0} passed / {1} failed.", fakePassed, fakeFailed);
            Console.WriteLine("Synthetic only: not WPF, SciChart rendering, a Windows build, a board or full self-test.");
            Console.WriteLine(ok ? "CAP-D70..D77 PASS" : "CAP-D70..D77 FAIL");
            return ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("CAP-D70..D77 ERROR: " + ex);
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
