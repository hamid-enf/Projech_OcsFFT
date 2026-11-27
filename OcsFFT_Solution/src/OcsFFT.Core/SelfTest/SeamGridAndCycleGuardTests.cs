// R552/R553: the best whole-cycle table length, the grid ratio's own
// properties, and the cycle-count guard that R553 added. Arithmetic only.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class SeamGridAndCycleGuardTests
    {
        private static bool Refused(Action action)
        {
            try { action(); }
            catch (ArgumentOutOfRangeException) { return true; }
            return false;
        }

        public static void Run()
        {
            SelfTestHost.Section("Best whole-cycle length (R552)");

            SelfTestHost.Check(LoopSeam.BestWholeCycleLength(1000.0, 10000.0, 1000, 900, 1100) == 1000,
                "R552: 1 kHz at 10 kHz wants a 1000-sample table, and the search finds it",
                "target 1000 in [900..1100] -> 1000");

            SelfTestHost.Check(LoopSeam.BestWholeCycleLength(1000.0, 10000.0, 1050, 900, 1100) == 1050,
                "R552: the nearest legal multiple wins, not the smallest one",
                "target 1050 -> 1050 (multiples of 10)");

            SelfTestHost.Check(LoopSeam.BestWholeCycleLength(1000.0, 10000.0, 1000, 901, 909) == -1,
                "R552: a range with no whole-cycle length returns -1 instead of a near miss",
                "[901..909] holds no multiple of 10 -> -1");

            SelfTestHost.Check(LoopSeam.BestWholeCycleLength(2500.0, 10000.0, 1003, 1000, 1004) == 1004,
                "R552: 2.5 kHz reduces to a 4-sample step, so the search walks 1000/1004",
                "gcd(2500,10000)=2500 -> step 4 -> target 1003 lands on 1004");

            SelfTestHost.Check(LoopSeam.BestWholeCycleLength(1000.0, 10000.0, 1000, 2, 90) == 90,
                "R552: when the target is out of range the closest legal length is still returned",
                "[2..90] -> 90");

            SelfTestHost.Check(Refused(() => LoopSeam.BestWholeCycleLength(1000.0, 10000.0, 1000, 1, 10)),
                "R552: a table shorter than two samples has no cycle to hold",
                "minLength 1 -> ArgumentOutOfRangeException");

            SelfTestHost.Section("Sample grid ratio properties (R552)");

            SelfTestHost.Check(Refused(() => new SampleGridRatio(20000.0, 10000.0, 8)),
                "R552: a source faster than its grid is refused",
                "20 kHz onto 10 kHz -> ArgumentOutOfRangeException");

            SelfTestHost.Check(Refused(() => new SampleGridRatio(double.NaN, 10000.0, 8))
                    && Refused(() => new SampleGridRatio(10000.0, 0.0, 8))
                    && Refused(() => new SampleGridRatio(10000.0, 10000.0, 0)),
                "R552: NaN, a zero grid rate and zero ticks are all refused",
                "NaN / 0 Hz / 0 ticks -> ArgumentOutOfRangeException");

            var identity = new SampleGridRatio(10000.0, 10000.0, 100000);
            SelfTestHost.Check(identity.AvailableTicks(1000, 100000) == 1000,
                "R552: an identity grid offers exactly one tick per source sample",
                "1000 samples -> 1000 ticks");

            bool aligned = true;
            for (int tick = 0; tick < 4; tick++)
            {
                int index; double fraction;
                identity.Position(tick, true, out index, out fraction);
                if (index != tick || fraction != 0.0) aligned = false;
            }
            SelfTestHost.Check(aligned,
                "R552: on an identity grid every tick lands on its own sample with no fraction",
                "ticks 0..3 -> index 0..3, fraction 0.000");

            SelfTestHost.Section("Cycle count guards (R553)");

            SelfTestHost.Check(Refused(() => LoopSeam.CycleCount(double.NaN, 10000.0, 1000)),
                "R553: a NaN frequency is refused instead of becoming zero cycles",
                "NaN -> ArgumentOutOfRangeException");

            SelfTestHost.Check(Refused(() => LoopSeam.CycleCount(double.PositiveInfinity, 10000.0, 1000)),
                "R553: an infinite frequency is refused",
                "+Inf -> ArgumentOutOfRangeException");

            SelfTestHost.Check(Refused(() => LoopSeam.CycleCount(-1000.0, 10000.0, 1000)),
                "R553: a negative frequency is refused, matching FoldFrequency",
                "-1000 Hz -> ArgumentOutOfRangeException");

            SelfTestHost.Check(Refused(() => LoopSeam.CycleCount(1000.0, 10000.0, 0)),
                "R553: an empty table still has no cycle count",
                "tableLength 0 -> ArgumentOutOfRangeException");

            SelfTestHost.Check(LoopSeam.CycleCount(1000.0, 10000.0, 1000) == 100
                    && LoopSeam.CycleCount(1000.0, 48000.0, 1024) == 21,
                "R553: the legal cases are unchanged by the new guard",
                "1 kHz @10 kHz/1000 -> 100 cycles, @48 kHz/1024 -> 21");
        }
    }
}
