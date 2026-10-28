using System;
using System.IO;
using Enf.OcsFFT.Core;

// Real Core and extracted UI methods with fake controls. This is not WPF,
// hardware, physical-clock validation, or the full self-test.
internal static class Program
{
    private static int Main()
    {
        string scratch = Path.Combine(Path.GetTempPath(), "enf-power-ac-" + Guid.NewGuid().ToString("N"));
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
            if (self.Failed != 0 || self.Passed < 100)
            {
                Console.WriteLine("POWER-P1..P5 FAIL: power section {0} passed / {1} failed.", self.Passed, self.Failed);
                return 1;
            }
            int coreFailed, uiFailed;
            int corePassed = PowerGuardChecks.Run(scratch, out coreFailed);
            int uiPassed = PowerWindowChecks.Run(scratch, out uiFailed);
            if (coreFailed != 0 || uiFailed != 0 || corePassed < 158 || uiPassed < 37)
            {
                Console.WriteLine("POWER-P1..P5 FAIL: Core {0}/{1}, extracted UI {2}/{3}.",
                    corePassed, coreFailed, uiPassed, uiFailed);
                return 1;
            }
            Console.WriteLine("POWER-P1..P5 PASS: Core {0}, extracted fake-window {1}, power section {2}/{3}; {4} other cases skipped.",
                corePassed, uiPassed, self.Passed, self.Failed, self.SkippedCases);
            Console.WriteLine("Synthetic only: physical alignment, WPF, hardware and a full app build are not verified.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("POWER-P1..P5 ERROR: " + ex);
            return 1;
        }
        finally
        {
            if (created)
            {
                try { Directory.Delete(scratch, true); }
                catch (IOException) { Console.Error.WriteLine("POWER-P1..P5: scratch cleanup failed: " + scratch); }
                catch (UnauthorizedAccessException) { Console.Error.WriteLine("POWER-P1..P5: scratch cleanup failed: " + scratch); }
            }
        }
    }
}
