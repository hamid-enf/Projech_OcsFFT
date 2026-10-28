using System;
using System.IO;
using Enf.OcsFFT.Core;

// Core plus extracted window methods with synthetic controls/files. This is
// not a WPF, device, physical alignment or full-application acceptance test.
internal static class Program
{
    private static int Main()
    {
        string scratch = Path.Combine(Path.GetTempPath(), "enf-poly-power-" + Guid.NewGuid().ToString("N"));
        bool created = false;
        try
        {
            if (Directory.Exists(scratch) || File.Exists(scratch))
                throw new IOException("The private scratch directory already exists.");
            Directory.CreateDirectory(scratch);
            created = true;
            SelfTestResult self = SelfTest.RunAll(delegate(string line)
            {
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Power & machines");
            int coreFailed, windowFailed;
            int corePassed = PolyPhaseCoreChecks.Run(out coreFailed);
            int windowPassed = PolyPhaseWindowChecks.Run(scratch, out windowFailed);
            if (self.Failed != 0 || self.Passed < 100 || coreFailed != 0 || windowFailed != 0
                || corePassed < 260 || windowPassed < 27)
            {
                Console.WriteLine("POWER-P6..P10 FAIL: Core {0}/{1}, fake window {2}/{3}, power section {4}/{5}.",
                    corePassed, coreFailed, windowPassed, windowFailed, self.Passed, self.Failed);
                return 1;
            }
            Console.WriteLine("POWER-P6..P10 PASS: Core {0}, fake window {1}, power section {2}/{3}; {4} other cases skipped.",
                corePassed, windowPassed, self.Passed, self.Failed, self.SkippedCases);
            Console.WriteLine("Synthetic only: WPF, physical alignment, calibration, hardware and full app build are not verified.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("POWER-P6..P10 ERROR: " + ex);
            return 1;
        }
        finally
        {
            if (created)
            {
                try { Directory.Delete(scratch, true); }
                catch (IOException) { Console.Error.WriteLine("POWER-P6..P10: scratch cleanup failed: " + scratch); }
                catch (UnauthorizedAccessException) { Console.Error.WriteLine("POWER-P6..P10: scratch cleanup failed: " + scratch); }
            }
        }
    }
}
