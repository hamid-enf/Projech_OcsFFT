namespace Enf.OcsFFT.Core
{
    /// <summary>
    /// F-01: the contract every early-returning test rests on. Tests such
    /// as AcAnalysisTests Check a prerequisite and return when it is false,
    /// leaving the dependent assertions unexecuted — which is only safe if
    /// the FAILED Check itself is counted, recorded and visible in the
    /// verdict. Otherwise a suite could run a fraction of its assertions
    /// and still look green. This case injects one failing Check into the
    /// host's own counters through the isolated probe and pins exactly what
    /// the runner must report, plus that the probe restores the live run.
    /// </summary>
    internal static class SelfTestContractTests
    {
        public static void Run()
        {
            bool restored;
            SelfTestResult probe = SelfTestHost.RunCheckContractProbe(out restored);
            SelfTestHost.Check(probe.Passed == 1,
                "F-01: the passed prerequisite of an early-returning test counts as passed",
                "probe Passed=" + probe.Passed);
            SelfTestHost.Check(probe.Failed == 1 && probe.Failures.Count == 1,
                "F-01: one failed Check increments Failed exactly once and records exactly one failure",
                "probe Failed=" + probe.Failed + " failures=" + probe.Failures.Count);
            SelfTestHost.Check(!probe.AllPassed,
                "F-01: a run whose prerequisite failed never reports AllPassed");
            SelfTestHost.Check(restored,
                "F-01: the contract probe restores the live run's counters, log and failure block untouched");
        }
    }
}
