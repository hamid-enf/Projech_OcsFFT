// R549: the loop-seam law and the table-grid quantiser. Numbers only.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class LoopSeamLawTests
    {
        private static double[] Sine(int n, double cycles)
        {
            double[] t = new double[n];
            for (int i = 0; i < n; i++) t[i] = Math.Sin(2.0 * Math.PI * cycles * i / n);
            return t;
        }

        public static void Run()
        {
            SelfTestHost.Section("Loop seam law and table grid (R549)");

            double[] whole = Sine(1000, 10.0);
            double wholeRatio = LoopSeam.SeamRatio(whole);
            SelfTestHost.Check(LoopSeam.IsSeamless(whole) && wholeRatio <= 1.5,
                "R549: a whole-cycle table wraps on a natural step, so it is seamless",
                "rho " + wholeRatio.ToString("F4") + " for a 10-cycle 1000-sample sine");

            double[] truncated = Sine(1000, 10.25);
            double cutRatio = LoopSeam.SeamRatio(truncated);
            SelfTestHost.Check(!LoopSeam.IsSeamless(truncated) && cutRatio > 2.0,
                "R549: a quarter-cycle cut is a seam the law refuses",
                "rho " + cutRatio.ToString("F4") + " for 10.25 cycles");

            double[] flat = new double[64];
            SelfTestHost.Check(LoopSeam.SeamRatio(flat) == 0.0 && LoopSeam.IsSeamless(flat),
                "R549: a constant table is seamless by definition (0 / eps -> 0)",
                "rho 0.0000, seamless");

            double folded = LoopSeam.FoldFrequency(1234.0, 10000.0, 1000);
            SelfTestHost.Check(Math.Abs(folded - 1230.0) < 1e-9,
                "R549: 1234 Hz folds to 1230 Hz on a 10 Hz table grid",
                "K = round(1234*1000/10000) = 123 -> " + folded.ToString("F3") + " Hz");

            SelfTestHost.Check(LoopSeam.CycleCount(1234.0, 10000.0, 1000) == 123,
                "R549: the cycle count is the rounded K, not a truncated one",
                "1234 Hz at 1000 samples / 10 kHz -> 123 cycles");

            double subGrid = LoopSeam.FoldFrequency(4.0, 10000.0, 1000);
            SelfTestHost.Check(subGrid == 0.0,
                "R549: below half a grid step the fold lands on DC",
                "4 Hz on a 10 Hz grid -> 0 Hz");

            SelfTestHost.Check(LoopSeam.CycleCount(4999.9, 10000.0, 1000) == 500,
                "R549: a frequency just under a half-grid boundary still rounds up",
                "4999.9 Hz -> 500 cycles (round, not floor)");
        }
    }
}
