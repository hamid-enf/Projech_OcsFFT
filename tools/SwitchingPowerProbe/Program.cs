using System;
using System.IO;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;

// Core and extracted handlers with fake controls, not WPF or real hardware.
internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--oracle") return SwitchingOracle.Emit();
        bool makeFixtures = args.Length == 1 && args[0] == "--make-fixtures";
        if (args.Length != 0 && !makeFixtures)
        {
            Console.Error.WriteLine("Usage: SwitchingPowerProbe [--make-fixtures | --oracle]");
            return 2;
        }
        string scratch = Path.Combine(Path.GetTempPath(), "enf-switching-probe-" + Guid.NewGuid().ToString("N"));
        bool created = false;
        try
        {
            if (Directory.Exists(scratch) || File.Exists(scratch)) throw new IOException("Scratch path already exists.");
            Directory.CreateDirectory(scratch); created = true;
            int f16, f17, f18, f19, f20;
            int p16 = SwitchingCoreChecks.Windows(out f16);
            int p17 = SwitchingCoreChecks.Numeric(out f17);
            int p18 = SwitchingCoreChecks.Events(out f18);
            int p19 = SwitchingCoreChecks.Captures(scratch, out f19);
            int p20 = PowerWindowChecks.RunSwitching(scratch, out f20);
            Console.WriteLine("P16 explicit windows Core: {0} passed / {1} failed", p16, f16);
            Console.WriteLine("P17 numeric integration Core: {0} passed / {1} failed", p17, f17);
            Console.WriteLine("P18 paired events Core: {0} passed / {1} failed", p18, f18);
            Console.WriteLine("P19 capture guard Core: {0} passed / {1} failed", p19, f19);
            Console.WriteLine("P20 fake window/state: {0} passed / {1} failed", p20, f20);
            SelfTestResult self = SelfTest.RunAll(delegate(string line)
            {
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Power & machines");
            Console.WriteLine("Power section: {0} passed / {1} failed; {2} other cases skipped.", self.Passed, self.Failed, self.SkippedCases);
            if (f16 + f17 + f18 + f19 + f20 != 0 || self.Failed != 0
                || p16 < 22 || p17 < 38 || p18 < 19 || p19 < 20 || p20 < 30 || self.Passed < 123)
            {
                Console.WriteLine("POWER-P16..P20 FAIL");
                return 1;
            }
            if (makeFixtures) MakeUiFixtures();
            Console.WriteLine("POWER-P16..P20 PASS");
            Console.WriteLine("Synthetic only: no real WPF, Windows build, physical deskew, calibration, board or full self-test.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("POWER-P16..P20 ERROR: " + ex);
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

    // Optional persistent synthetic files for a separate, manual real-WPF check.
    // This private temp folder is NOT removed by the test runner.
    private static void MakeUiFixtures()
    {
        string folder = Path.Combine(Path.GetTempPath(), "enf-switching-ui-" + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(folder) || File.Exists(folder)) throw new IOException("Fixture path already exists.");
        Directory.CreateDirectory(folder);
        string voltage = Path.Combine(folder, "voltage.enfcap");
        string current = Path.Combine(folder, "current.enfcap");
        try
        {
            CaptureFile.Save(voltage, PowerGuardChecks.Capture(new[] { 0.0, 2, 4, 6, 8, 10, 12, 14 }, 2));
            CaptureFile.Save(current, PowerGuardChecks.Capture(new[] { 1.0, 1, 1, 1, 1, 1, 1, 1 }, 2));
            SwitchingPairResult check = SwitchingPowerAnalysis.AnalyzeCapturesAssumingAligned(
                CaptureFile.Load(voltage), CaptureFile.Load(current), "", true,
                new SwitchingSampleWindow(4, 7), new SwitchingSampleWindow(0, 4), 100);
            if (check.SumSignedEnergyJoules != 24.5 || check.EstimatedRepeatedPowerWatts != 2450)
                throw new InvalidDataException("Synthetic UI fixture verification failed.");
        }
        catch
        {
            try { Directory.Delete(folder, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
        Console.WriteLine("Synthetic UI fixture folder (delete when finished): " + folder);
        Console.WriteLine("Voltage file: " + voltage);
        Console.WriteLine("Current file: " + current);
        Console.WriteLine("UI fixture: ON 4..7, OFF 0..4, 100 Hz; expect sum 24.5 J and estimate 2450 W.");
    }
}
