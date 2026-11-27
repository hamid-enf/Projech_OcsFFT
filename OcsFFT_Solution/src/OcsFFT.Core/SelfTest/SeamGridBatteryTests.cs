// R561: the seam and grid battery. Arithmetic only.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class SeamGridBatteryTests
    {
        private static double[] Sine(int n, double cycles)
        {
            double[] t = new double[n];
            for (int i = 0; i < n; i++) t[i] = Math.Sin(2.0 * Math.PI * cycles * i / n);
            return t;
        }

        private static bool Refused(Action action)
        {
            try { action(); }
            catch (ArgumentOutOfRangeException) { return true; }
            return false;
        }

        public static void Run()
        {
            SelfTestHost.Section("Seam and grid battery (R561)");

            double rampRatio = LoopSeam.SeamRatio(new[] { 0.0, 1.0, 2.0, 3.0 });
            SelfTestHost.Check(Math.Abs(rampRatio - 3.0) < 1e-12 && !LoopSeam.IsSeamless(new[] { 0.0, 1.0, 2.0, 3.0 }),
                "R561: a rising ramp wraps by three natural steps and is refused",
                "rho 3.000 on [0 1 2 3]");

            double[] step2 = { 0.0, 1.0 };
            SelfTestHost.Check(Math.Abs(LoopSeam.SeamRatio(step2) - 1.0) < 1e-12 && LoopSeam.IsSeamless(step2),
                "R561: a two-sample step wraps by exactly one step, so it is legal",
                "rho 1.000 on [0 1]");

            SelfTestHost.Check(LoopSeam.SeamRatio(new[] { 5.0 }) == 0.0,
                "R561: a one-sample table has no seam to measure", "rho 0.000");

            SelfTestHost.Check(LoopSeam.SeamRatio(new[] { 2.0, 2.0, 2.0 }) == 0.0 && LoopSeam.IsSeamless(new[] { 2.0, 2.0, 2.0 }),
                "R561: a constant table is seamless", "rho 0.000");

            bool nullRefused = false;
            try { LoopSeam.SeamRatio(null); }
            catch (ArgumentNullException) { nullRefused = true; }
            SelfTestHost.Check(nullRefused, "R561: a missing table is refused", "null -> ArgumentNullException");

            double[] whole = Sine(512, 8.0);
            SelfTestHost.Check(LoopSeam.IsSeamless(whole) && LoopSeam.SeamRatio(whole) <= 1.5,
                "R561: an eight-cycle table on 512 samples is seamless",
                "rho " + LoopSeam.SeamRatio(whole).ToString("F4"));

            double[] cut = Sine(512, 8.25);
            SelfTestHost.Check(!LoopSeam.IsSeamless(cut) && LoopSeam.SeamRatio(cut) > 2.0,
                "R561: a quarter cycle of extra length is a seam",
                "rho " + LoopSeam.SeamRatio(cut).ToString("F3") + " for 8.25 cycles");

            SelfTestHost.Check(LoopSeam.FoldFrequency(1000.0, 10000.0, 1000) == 1000.0,
                "R561: a frequency already on the grid does not move", "1000 Hz stays 1000 Hz");
            SelfTestHost.Check(LoopSeam.FoldFrequency(0.0, 10000.0, 1000) == 0.0,
                "R561: zero folds to zero", "0 Hz stays DC");
            SelfTestHost.Check(LoopSeam.FoldFrequency(4996.0, 10000.0, 1000) == 5000.0,
                "R561: 4996 Hz folds up to the Nyquist bin", "5000 Hz");
            SelfTestHost.Check(LoopSeam.FoldFrequency(9996.0, 10000.0, 1000) == 10000.0
                    && LoopSeam.CycleCount(9996.0, 10000.0, 1000) == 1000,
                "R561: the fold reports the grid value it lands on, it does not wrap it",
                "9996 Hz -> 1000 cycles -> 10000 Hz reported as is");
            SelfTestHost.Check(LoopSeam.CycleCount(0.0, 10000.0, 1000) == 0,
                "R561: zero frequency is zero cycles", "0 cycles");

            SelfTestHost.Check(LoopSeam.BestWholeCycleLength(1000.0, 10000.0, 1000, 900, 1100) == 1000,
                "R561: the best length for 1 kHz at 10 kHz is a thousand samples", "1000");
            SelfTestHost.Check(LoopSeam.BestWholeCycleLength(3000.0, 10000.0, 1000, 900, 1100) == 1000,
                "R561: 3 kHz reduces to the same ten-sample step", "1000");
            SelfTestHost.Check(LoopSeam.BestWholeCycleLength(1000.0, 10000.0, 1000, 901, 909) == -1,
                "R561: no legal length in range reports minus one", "-1");
            SelfTestHost.Check(Refused(() => LoopSeam.BestWholeCycleLength(1000.0, 10000.0, 1000, 1, 10)),
                "R561: a one-sample minimum is refused", "minLength 1 -> refused");
            SelfTestHost.Check(Refused(() => LoopSeam.CycleCount(double.NaN, 10000.0, 1000))
                    && Refused(() => LoopSeam.CycleCount(-1.0, 10000.0, 1000)),
                "R561: the cycle count still refuses NaN and negatives", "both refused");
            SelfTestHost.Check(Refused(() => LoopSeam.FoldFrequency(double.NaN, 10000.0, 1000)),
                "R561: the fold refuses a NaN frequency", "NaN -> refused");

            var grid = new SampleGridRatio(10000.0, 10000.0, 100000);
            SelfTestHost.Check(grid.AvailableTicks(1000, 100000) == 1000 && grid.AvailableTicks(500, 100) == 100,
                "R561: an identity grid offers one tick per sample and honours the cap",
                "1000 and a capped 100");
            bool aligned = true;
            for (int tick = 0; tick < 8; tick++)
            {
                int index; double fraction;
                grid.Position(tick, true, out index, out fraction);
                if (index != tick || fraction != 0.0) aligned = false;
            }
            SelfTestHost.Check(aligned, "R561: identity ticks never carry a fraction",
                "ticks 0..7 land on samples 0..7");
            SelfTestHost.Check(Refused(() => new SampleGridRatio(20000.0, 10000.0, 8))
                    && Refused(() => new SampleGridRatio(10000.0, 10000.0, 0)),
                "R561: a fast source and a zero tick budget are refused", "both refused");
            SelfTestHost.Check(Refused(() => new SampleGridRatio(double.NaN, 10000.0, 8))
                    && Refused(() => new SampleGridRatio(10000.0, double.NaN, 8)),
                "R561: NaN on either side of the grid is refused", "both refused");
        }
    }
}
