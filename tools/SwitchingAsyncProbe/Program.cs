using System;
using System.IO;
using Enf.OcsFFT.Core;

// Synthetic Core plus generated, instrumented code and fake controls/context.
// Not WPF, Windows build, physical timing, calibration, or a board test.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--benchmark")
        {
            try { return PowerWindowChecks.RunBenchmark(); }
            catch (Exception ex) { Console.Error.WriteLine("Synthetic benchmark ERROR: " + ex); return 1; }
        }
        if (args.Length != 0)
        {
            Console.Error.WriteLine("Usage: SwitchingAsyncProbe [--benchmark]");
            return 2;
        }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-switch-async-" + Guid.NewGuid().ToString("N"));
        bool created = false;
        try
        {
            if (Directory.Exists(scratch) || File.Exists(scratch)) throw new IOException("Scratch path already exists.");
            Directory.CreateDirectory(scratch); created = true;
            int[] minima = { 0, 13, 15, 8, 9, 8, 9, 4, 8 };
            int total = 0, failed = 0, seen = 0;
            for (int group = 1; group <= 8; group++)
            {
                int errors;
                int count = group == 1 ? SwitchingAsyncCoreCases.CoreApi(out errors)
                    : group == 2 ? SwitchingAsyncCoreCases.Checkpoints(out errors)
                    : PowerWindowChecks.RunAsync(group, scratch, out errors);
                Console.WriteLine("SW-A{0}: {1} passed / {2} failed", group, count, errors);
                total += count; failed += errors; seen |= 1 << group;
                if (count < minima[group]) { failed++; Console.WriteLine("  [FAIL] group fell below minimum " + minima[group]); }
            }
            SelfTestResult self = SelfTest.RunAll(delegate(string line)
            { if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line); }, "Power & machines");
            Console.WriteLine("Power section: {0} passed / {1} failed; {2} other cases skipped.", self.Passed, self.Failed, self.SkippedCases);
            if (failed != 0 || seen != 0x1FE || total < 74 || self.Failed != 0 || self.Passed < 127)
            {
                Console.WriteLine("SW-A1..A8 FAIL (group mask 0x{0:X}, total {1}, failures {2}).", seen, total, failed);
                return 1;
            }
            Console.WriteLine("SW-A1..A8 PASS ({0} synthetic checks)", total);
            Console.WriteLine("Synthetic only: no real WPF/Windows build, hardware, deskew, calibration, DPT certification or full self-test.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("SW-A1..A8 ERROR: " + ex);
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
