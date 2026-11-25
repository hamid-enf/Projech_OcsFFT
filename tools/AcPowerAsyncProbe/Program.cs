using System;
using System.IO;
using Enf.OcsFFT.Core;

// Synthetic Core and generated fake controls/context. Not real WPF, a
// Windows build, full self-test, physical alignment, calibration or hardware.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--oracle") return AcOracle.Emit();
        if (args.Length != 0)
        {
            Console.Error.WriteLine("Usage: AcPowerAsyncProbe [--oracle]");
            return 2;
        }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-ac-async-" + Guid.NewGuid().ToString("N"));
        bool created = false;
        try
        {
            if (Directory.Exists(scratch) || File.Exists(scratch)) throw new IOException("Scratch path already exists.");
            Directory.CreateDirectory(scratch); created = true;
            int[] minima = { 0, 13, 24, 10, 7, 9, 15, 12, 8 };
            int total = 0, failed = 0, seen = 0;
            for (int group = 1; group <= 8; group++)
            {
                int errors;
                int count = group == 1 ? AcPowerCoreCases.CoreApi(out errors)
                    : group == 2 ? AcPowerCoreCases.Checkpoints(out errors)
                    : PowerWindowChecks.RunAcAsync(group, scratch, out errors);
                Console.WriteLine("AC-A{0}: {1} passed / {2} failed", group, count, errors);
                total += count; failed += errors; seen |= 1 << group;
                if (count < minima[group]) { failed++; Console.WriteLine("  [FAIL] group fell below minimum " + minima[group]); }
            }
            SelfTestResult self = SelfTest.RunAll(delegate(string line)
            { if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line); }, "Power & machines");
            Console.WriteLine("Power section: {0} passed / {1} failed; {2} other cases skipped.", self.Passed, self.Failed, self.SkippedCases);
            if (failed != 0 || seen != 0x1FE || total < 98 || self.Failed != 0 || self.Passed < 132)
            {
                Console.WriteLine("AC-A1..A8 FAIL (group mask 0x{0:X}, total {1}, failures {2}).", seen, total, failed);
                return 1;
            }
            Console.WriteLine("AC-A1..A8 PASS ({0} synthetic checks)", total);
            Console.WriteLine("Synthetic only: no real WPF/Windows build, hardware, physical alignment, calibration or full self-test.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("AC-A1..A8 ERROR: " + ex);
            return 1;
        }
        finally
        {
            if (created)
            {
                try { Directory.Delete(scratch, true); }
                catch (IOException) { Console.Error.WriteLine("Scratch cleanup failed: " + scratch); }
                catch (UnauthorizedAccessException) { Console.Error.WriteLine("Scratch cleanup failed: " + scratch); }
            }
        }
    }
}
