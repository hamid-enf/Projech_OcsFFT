using System;
using System.IO;
using Enf.OcsFFT.Core;

// Synthetic runner: Core and extracted handlers with fake controls, not WPF.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--oracle") return ProfilerOracle.Emit();
        if (args.Length != 0)
        {
            Console.Error.WriteLine("Usage: PowerProfilerProbe [--oracle]");
            return 2;
        }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-power-profiler-" + Guid.NewGuid().ToString("N"));
        bool created = false;
        try
        {
            if (Directory.Exists(scratch) || File.Exists(scratch)) throw new IOException("Scratch path already exists.");
            Directory.CreateDirectory(scratch); created = true;
            int f11, f12, f13, f14, f15;
            int p11 = ProfilerWindowChecks.Files(scratch, out f11);
            int p12 = ProfilerCoreChecks.Integration(out f12);
            int p13 = ProfilerCoreChecks.Battery(out f13);
            int p14 = ProfilerCoreChecks.Compare(out f14);
            int p15 = ProfilerWindowChecks.Ui(scratch, out f15);
            Console.WriteLine("P11 file/input fake-window: {0} passed / {1} failed", p11, f11);
            Console.WriteLine("P12 profile/bands Core: {0} passed / {1} failed", p12, f12);
            Console.WriteLine("P13 battery Core: {0} passed / {1} failed", p13, f13);
            Console.WriteLine("P14 comparison Core: {0} passed / {1} failed", p14, f14);
            Console.WriteLine("P15 display/state fake-window: {0} passed / {1} failed", p15, f15);
            SelfTestResult self = SelfTest.RunAll(delegate(string line)
            {
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Power & machines");
            Console.WriteLine("Power section: {0} passed / {1} failed; {2} other cases skipped.", self.Passed, self.Failed, self.SkippedCases);
            if (f11 + f12 + f13 + f14 + f15 != 0 || self.Failed != 0
                || p11 < 20 || p12 < 72 || p13 < 72 || p14 < 22 || p15 < 32 || self.Passed < 113)
            {
                Console.WriteLine("POWER-P11..P15 FAIL");
                return 1;
            }
            Console.WriteLine("POWER-P11..P15 PASS");
            Console.WriteLine("Synthetic only: no real WPF, Windows build, calibration, board or full self-test.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("POWER-P11..P15 ERROR: " + ex);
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
