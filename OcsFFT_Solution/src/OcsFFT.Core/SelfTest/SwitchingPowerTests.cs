// =====================================================================
// ENF OcsFFT — Core / SelfTest / SwitchingPowerTests.cs
// Synthetic pins for explicit-window sampled power; not a DPT or board test.
// =====================================================================
using System;
using Enf.OcsFFT.Core.Power;

namespace Enf.OcsFFT.Core
{
    internal static class SwitchingPowerTests
    {
        public static void Run()
        {
            double[] volts = { 0, 2, 4, 6, 8, 10, 12, 14 };
            double[] amps = { 1, 1, 1, 1, 1, 1, 1, 1 };
            var on = new SwitchingSampleWindow(4, 7);
            var off = new SwitchingSampleWindow(0, 4);
            var whole = SwitchingPowerAnalysis.IntegrateWindow(volts, amps, 2, new SwitchingSampleWindow(0, 7));
            SelfTest.Check(whole.DurationSeconds == 3.5 && whole.SignedEnergyJoules == 24.5,
                "switching: inclusive endpoint trapezoid uses seven intervals, not eight samples");
            var pair = SwitchingPowerAnalysis.Analyze(volts, amps, 2, on, off, null);
            SelfTest.Check(pair.OnWindow.SignedEnergyJoules == 16.5 && pair.OffWindow.SignedEnergyJoules == 8,
                "switching: user-labelled ON can follow OFF and their shared endpoint is allowed");
            SelfTest.Check(pair.SumSignedEnergyJoules == 24.5 && !pair.EstimatedRepeatedPowerWatts.HasValue,
                "switching: no frequency means no repeated-event power estimate");
            pair = SwitchingPowerAnalysis.Analyze(volts, amps, 2, on, off, 100);
            SelfTest.Check(pair.EstimatedRepeatedPowerWatts == 2450,
                "switching: the supplied repetition assumption produces an estimate");
            var signed = SwitchingPowerAnalysis.IntegrateWindow(new[] { 1.0, 1, 1, 1 },
                new[] { 2e16, 0, 1, -2e16 }, 1, new SwitchingSampleWindow(0, 3));
            SelfTest.Check(signed.SignedEnergyJoules == 1 && signed.HasNegativeSampledPower,
                "switching: signed cancellation retains the small contribution");
            SelfTest.CheckThrows<ArgumentException>(delegate { new SwitchingSampleWindow(3, 3); },
                "switching: a zero-width sample window is refused");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                SwitchingPowerAnalysis.Analyze(volts, amps, 2,
                    new SwitchingSampleWindow(0, 3), new SwitchingSampleWindow(2, 4), null);
            }, "switching: overlapping intervals are refused");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                SwitchingPowerAnalysis.Analyze(volts, amps, 2, on, off, double.NaN);
            }, "switching: a nonfinite repetition frequency is refused");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                SwitchingPowerAnalysis.IntegrateWindow(new[] { double.Epsilon, double.Epsilon },
                    new[] { 1.0, 1.0 }, 1, new SwitchingSampleWindow(0, 1));
            }, "switching: nonzero endpoint weighting cannot silently underflow to zero");
            SelfTest.CheckThrows<ArgumentException>(delegate
            {
                SwitchingPowerAnalysis.IntegrateWindow(new[] { double.NaN, 1.0 },
                    new[] { 1.0, 1.0 }, 1, new SwitchingSampleWindow(0, 1));
            }, "switching: a selected nonfinite sample is refused");
        }
    }
}
