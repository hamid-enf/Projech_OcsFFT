using System;
using System.IO;
using Enf.OcsFFT.Core;

// Focused Windows-bench command for Core planning and the real hub with
// synthetic feeds. This is not WPF, a hardware test or the full self-test.
internal static class Program
{
    private static int Main()
    {
        int msoChecks = 0;
        string scratch = null;
        bool created = false;
        string oldTemp = Environment.GetEnvironmentVariable("TEMP");
        string oldTmp = Environment.GetEnvironmentVariable("TMP");
        string oldTmpDir = Environment.GetEnvironmentVariable("TMPDIR");
        try
        {
            scratch = Path.Combine(Path.GetTempPath(), "enf-cap-m9-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(scratch) || File.Exists(scratch))
                throw new IOException("The private test directory already exists.");
            Directory.CreateDirectory(scratch);
            created = true;
            // Restrict the older capture-section fixtures to this process's
            // private directory too, never a user's permanent TEMP setting.
            Environment.SetEnvironmentVariable("TEMP", scratch);
            Environment.SetEnvironmentVariable("TMP", scratch);
            Environment.SetEnvironmentVariable("TMPDIR", scratch);
            string actual = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string expected = Path.GetFullPath(scratch).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Could not isolate the test temporary directory.");

            SelfTestResult result = SelfTest.RunAll(delegate(string line)
            {
                if (line.StartsWith("  [PASS] CAP-M9:", StringComparison.Ordinal)) msoChecks++;
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal)) Console.WriteLine(line);
            }, "Capture & session");
            if (result.Failed != 0 || msoChecks < 30)
            {
                Console.WriteLine("CAP-M9 FAIL: {0} MSO checks passed; {1} capture assertions failed.",
                    msoChecks, result.Failed);
                return 1;
            }
            int hubFailed;
            int hubPassed = HubChecks.Run(out hubFailed);
            if (hubFailed != 0 || hubPassed < 14)
            {
                Console.WriteLine("CAP-M9 FAIL: synthetic hub {0} passed, {1} failed.", hubPassed, hubFailed);
                return 1;
            }
            int producerFailed;
            int producerPassed = ProducerChecks.Run(out producerFailed);
            if (producerFailed != 0 || producerPassed < 63)
            {
                Console.WriteLine("CAP-M14..M18 FAIL: producer hub {0} passed, {1} failed.", producerPassed, producerFailed);
                return 1;
            }
            int frontEndFailed;
            int frontEndPassed = FrontEndChecks.Run(out frontEndFailed);
            if (frontEndFailed != 0 || frontEndPassed < 56)
            {
                Console.WriteLine("CAP-M19..M20 FAIL: Core/observed hub {0} passed, {1} failed.", frontEndPassed, frontEndFailed);
                return 1;
            }
            int scopeFailed;
            int scopePassed = ExtractedScopeChecks.Run(out scopeFailed);
            if (scopeFailed != 0 || scopePassed < 63)
            {
                Console.WriteLine("CAP-M19..M23 FAIL: extracted scope {0} passed, {1} failed.", scopePassed, scopeFailed);
                return 1;
            }
            int versionFailed;
            int versionPassed = SnapshotRevisionChecks.Run(out versionFailed);
            if (versionFailed != 0 || versionPassed < 22)
            {
                Console.WriteLine("CAP-M24 FAIL: ring mutation versions {0} passed, {1} failed.", versionPassed, versionFailed);
                return 1;
            }
            int coherenceFailed;
            int coherencePassed = SnapshotCoherenceChecks.Run(out coherenceFailed);
            if (coherenceFailed != 0 || coherencePassed < 37)
            {
                Console.WriteLine("CAP-M25..M28 FAIL: extracted MSO snapshot {0} passed, {1} failed.", coherencePassed, coherenceFailed);
                return 1;
            }
            int scratchFailed;
            int scratchPassed = MsoScratchBufferChecks.Run(out scratchFailed);
            if (scratchFailed != 0 || scratchPassed < 17)
            {
                Console.WriteLine("MSO-S1..S7 FAIL: scratch leases {0} passed, {1} failed.", scratchPassed, scratchFailed);
                return 1;
            }
            int retryFailed;
            int retryPassed = LiveRetryChecks.Run(out retryFailed);
            if (retryFailed != 0 || retryPassed < 45)
            {
                Console.WriteLine("MSO-A FAIL: live retry {0} passed, {1} failed.", retryPassed, retryFailed);
                return 1;
            }
            int windowFailed;
            int windowPassed = SnapshotWindowFixture.WindowCasesRunner.Run(out windowFailed);
            if (windowFailed != 0 || windowPassed < 177)
            {
                Console.WriteLine("CAP-M27 FAIL: extracted fake-window {0} passed, {1} failed.", windowPassed, windowFailed);
                return 1;
            }
            Console.WriteLine("MSO-A1..A7 PASS: {0} live-retry checks and {1} fake-window checks (synthetic; not WPF or hardware).", retryPassed, windowPassed);
            Console.WriteLine("MSO-S1..S7 PASS: {0} scratch-lease checks and {1} extracted snapshot checks (synthetic; not WPF or hardware).", scratchPassed, coherencePassed);
            Console.WriteLine("CAP-M24..M28 PASS: {0} ring-version, {1} extracted MSO snapshot, and {2} fake-window checks passed (synthetic; not WPF or hardware).", versionPassed, coherencePassed, windowPassed);
            Console.WriteLine("CAP-M19..M23 PASS: {0} Core/hub and {1} extracted-scope checks passed (synthetic; not WPF or hardware).", frontEndPassed, scopePassed);
            Console.WriteLine("CAP-M9 PASS: {0} planner checks; synthetic hub {1} passed; capture section {2} passed, {3} failed; {4} other cases skipped.",
                msoChecks, hubPassed, result.Passed, result.Failed, result.SkippedCases);
            Console.WriteLine("CAP-M14..M18 PASS: {0} producer and ring checks passed (synthetic; not WPF or hardware).", producerPassed);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("CAP-M9 ERROR: " + ex);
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
                catch (IOException) { Console.Error.WriteLine("CAP-M9: private scratch cleanup failed: " + scratch); }
                catch (UnauthorizedAccessException) { Console.Error.WriteLine("CAP-M9: private scratch cleanup failed: " + scratch); }
            }
        }
    }
}
