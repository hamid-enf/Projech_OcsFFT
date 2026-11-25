// PYR-L1..L8: Core plus extracted Scope/chart with fake controls. Not WPF.
using System;
using System.IO;
using Enf.OcsFFT.Core;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--benchmark")
        {
            try { return Benchmark.Run(); }
            catch (Exception ex) { Console.Error.WriteLine("PYR-L benchmark ERROR: " + ex); return 1; }
        }
        if (args.Length != 0) { Console.Error.WriteLine("Usage: PyramidZoomProbe [--benchmark]"); return 2; }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-pyramid-zoom-" + Guid.NewGuid().ToString("N"));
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
            int[] corePins = new int[6];
            SelfTestResult result = SelfTest.RunAll(delegate(string line)
            {
                for (int i = 0; i < corePins.Length; i++)
                    if (line.StartsWith("  [PASS] PYR-L" + (i + 1) + ":", StringComparison.Ordinal)) corePins[i]++;
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Capture & session");
            int[] coreMinimum = { 5, 5, 4, 5, 7, 3 };
            bool ok = result.Failed == 0;
            for (int i = 0; i < corePins.Length; i++)
            {
                bool group = corePins[i] >= coreMinimum[i]; ok &= group;
                Console.WriteLine("PYR-L{0}: Core {1}/{2} {3}", i + 1, corePins[i], coreMinimum[i], group ? "PASS" : "FAIL");
            }
            int ui7 = 0, ui8 = 0, fakeFailures = 0, oracle = 0, stress = 0;
            if (ok)
            {
                ScopeOracle.Run(out ui7, out ui8, out fakeFailures);
                if (fakeFailures == 0) { oracle = ViewportOracle.Run(); stress = SlotStress.Run(); }
            }
            else Console.WriteLine("Fake Scope/chart skipped because a required Core group failed.");
            ok &= ui7 >= 13 && ui8 >= 18 && fakeFailures == 0 && oracle == 3000 && stress == 300;
            Console.WriteLine("PYR-L7: fake Scope/chart {0}/13 {1}", ui7, ui7 >= 13 ? "PASS" : "FAIL");
            Console.WriteLine("PYR-L8: fake lifecycle {0}/18 {1}", ui8, ui8 >= 18 ? "PASS" : "FAIL");
            Console.WriteLine("Capture section: {0} passed / {1} failed; {2} other cases skipped.",
                result.Passed, result.Failed, result.SkippedCases);
            Console.WriteLine("Synthetic only: not WPF, real SciChart, a Windows build, a board or full self-test.");
            Console.WriteLine(ok ? "PYR-L1..L8 PASS" : "PYR-L1..L8 FAIL");
            return ok ? 0 : 1;
        }
        catch (Exception ex) { Console.Error.WriteLine("PYR-L1..L8 ERROR: " + ex); return 1; }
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
