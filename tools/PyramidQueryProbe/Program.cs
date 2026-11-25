// PYR-Q1..Q8: synthetic Core and independent source/ledger oracle, not WPF.
using System;
using System.IO;
using Enf.OcsFFT.Core;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length != 0) { Console.Error.WriteLine("Usage: PyramidQueryProbe"); return 2; }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-pyramid-query-" + Guid.NewGuid().ToString("N"));
        string oldTemp = Environment.GetEnvironmentVariable("TEMP"), oldTmp = Environment.GetEnvironmentVariable("TMP");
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
            int[] pins = new int[8];
            SelfTestResult result = SelfTest.RunAll(delegate(string line) {
                for (int i = 0; i < pins.Length; i++)
                    if (line.StartsWith("  [PASS] PYR-Q" + (i + 1) + ":", StringComparison.Ordinal)) pins[i]++;
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Capture & session");
            int[] minimum = { 4, 4, 2, 5, 2, 1, 3, 2 };
            bool ok = result.Failed == 0;
            for (int i = 0; i < pins.Length; i++)
            {
                bool group = pins[i] >= minimum[i]; ok &= group;
                Console.WriteLine("PYR-Q{0}: Core {1}/{2} {3}", i + 1, pins[i], minimum[i], group ? "PASS" : "FAIL");
            }
            int oracle = 0, stress = 0;
            if (ok) { oracle = QueryOracle.Run(); stress = SlotStress.Run(); }
            else Console.WriteLine("Oracle and stress skipped because a required Core group failed.");
            ok &= oracle == 2000 && stress == 300;
            Console.WriteLine("Capture section: {0} passed / {1} failed; {2} other cases skipped.",
                result.Passed, result.Failed, result.SkippedCases);
            Console.WriteLine("Synthetic only: not WPF, real SciChart, a Windows build, a board or full self-test.");
            Console.WriteLine(ok ? "PYR-Q1..Q8 PASS" : "PYR-Q1..Q8 FAIL");
            return ok ? 0 : 1;
        }
        catch (Exception ex) { Console.Error.WriteLine("PYR-Q1..Q8 ERROR: " + ex); return 1; }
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
