// PYR-I1..I8: Core and source-extracted fake Scope; not WPF or hardware.
using System;
using System.IO;
using Enf.OcsFFT.Core;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length != 0) { Console.Error.WriteLine("Usage: PyramidIntegrityProbe"); return 2; }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-pyramid-integrity-" + Guid.NewGuid().ToString("N"));
        string oldTemp = Environment.GetEnvironmentVariable("TEMP"), oldTmp = Environment.GetEnvironmentVariable("TMP");
        string oldTmpDir = Environment.GetEnvironmentVariable("TMPDIR"); bool created = false;
        try
        {
            if (Directory.Exists(scratch) || File.Exists(scratch)) throw new IOException("Scratch path already exists.");
            Directory.CreateDirectory(scratch); created = true;
            Environment.SetEnvironmentVariable("TEMP", scratch); Environment.SetEnvironmentVariable("TMP", scratch);
            Environment.SetEnvironmentVariable("TMPDIR", scratch);
            string actual = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string expected = Path.GetFullPath(scratch).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Could not isolate the test temporary directory.");
            int[] pins = new int[6];
            SelfTestResult result = SelfTest.RunAll(delegate(string line) {
                for (int i = 0; i < pins.Length; i++)
                    if (line.StartsWith("  [PASS] PYR-I" + (i + 1) + ":", StringComparison.Ordinal)) pins[i]++;
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Capture & session");
            int[] minimum = { 11, 7, 4, 5, 6, 6 }; bool ok = result.Failed == 0;
            for (int i = 0; i < pins.Length; i++)
            {
                bool group = pins[i] >= minimum[i]; ok &= group;
                Console.WriteLine("PYR-I{0}: Core {1}/{2} {3}", i + 1, pins[i], minimum[i], group ? "PASS" : "FAIL");
            }
            int i7 = 0, i8 = 0, fakeFailures = 0, oracle = 0, stress = 0;
            if (ok)
            {
                ScopeIntegrity.Run(out i7, out i8, out fakeFailures);
                if (fakeFailures == 0) { oracle = SeamOracle.Run(); stress = IdentityStress.Run(); }
            }
            else Console.WriteLine("Fake Scope/oracle skipped because Capture Core failed.");
            ok &= i7 >= 10 && i8 >= 17 && fakeFailures == 0 && oracle == 5000 && stress == 120;
            Console.WriteLine("PYR-I7: fake seam/validation {0}/10 {1}", i7, i7 >= 10 ? "PASS" : "FAIL");
            Console.WriteLine("PYR-I8: fake source/rate/metadata {0}/17 {1}", i8, i8 >= 17 ? "PASS" : "FAIL");
            Console.WriteLine("Capture section: {0} passed / {1} failed; {2} other cases skipped.",
                result.Passed, result.Failed, result.SkippedCases);
            Console.WriteLine("Synthetic only: not WPF, real SciChart, a Windows build, a board or full self-test.");
            Console.WriteLine(ok ? "PYR-I1..I8 PASS" : "PYR-I1..I8 FAIL");
            return ok ? 0 : 1;
        }
        catch (Exception ex) { Console.Error.WriteLine("PYR-I1..I8 ERROR: " + ex); return 1; }
        finally
        {
            Environment.SetEnvironmentVariable("TEMP", oldTemp); Environment.SetEnvironmentVariable("TMP", oldTmp);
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
