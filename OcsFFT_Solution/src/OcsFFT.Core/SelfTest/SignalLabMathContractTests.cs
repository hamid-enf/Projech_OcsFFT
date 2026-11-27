// R544 (SL-14): the Signal Lab math contract — equal-length only, no implicit
// zero tail, fixed AM depth and a fixed numeric soft-clip ceiling. Numbers only;
// the DAC and its rail are not involved.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class SignalLabMathContractTests
    {
        public static void Run()
        {
            SelfTestHost.Section("Signal Lab math contract (R544/SL-14)");

            double[] a = { 1.0, -2.0, 0.5 };
            double[] b = { 0.25, 4.0, -1.0 };

            double[] sum = SignalLabDacPlanner.ComputeMath(a, b, SignalLabMathOp.Sum);
            double[] diff = SignalLabDacPlanner.ComputeMath(a, b, SignalLabMathOp.Subtract);
            double[] prod = SignalLabDacPlanner.ComputeMath(a, b, SignalLabMathOp.Multiply);
            SelfTestHost.Check(sum.Length == 3 && Math.Abs(sum[0] - 1.25) < 1e-12
                    && Math.Abs(sum[1] - 2.0) < 1e-12 && Math.Abs(sum[2] + 0.5) < 1e-12
                    && Math.Abs(diff[2] - 1.5) < 1e-12
                    && Math.Abs(prod[1] + 8.0) < 1e-12,
                "R544: add, subtract and multiply are sample-synchronous on equal lengths",
                "sum [1.250, 2.000, -0.500], diff[2] 1.500, prod[1] -8.000");

            double[] am = SignalLabDacPlanner.ComputeMath(new[] { 1.0 }, new[] { 2.0 }, SignalLabMathOp.AmModulate);
            SelfTestHost.Check(Math.Abs(am[0] - 2.0) < 1e-12,
                "R544: AM depth is a fixed 0.5 per B unit (A=1, B=2 -> exactly 2)",
                "out " + am[0].ToString("F6") + " = 1 * (1 + 0.5 * 2)");

            double[] clip = SignalLabDacPlanner.ComputeMath(new[] { 1000.0, 3.0 }, new[] { 1000.0, 3.0 },
                SignalLabMathOp.SoftClipSum);
            SelfTestHost.Check(clip[0] <= 3.0 && Math.Abs(clip[0] - 3.0) < 1e-9
                    && Math.Abs(clip[1] - 3.0 * Math.Tanh(2.0)) < 1e-12,
                "R544: the soft clip is 3*tanh((A+B)/3) with a hard ceiling of 3, not a DAC rail",
                "huge " + clip[0].ToString("F9") + ", (3,3) " + clip[1].ToString("F9"));

            double[] max = SignalLabDacPlanner.ComputeMath(new[] { -1.0, 5.0 }, new[] { 2.0, 0.0 },
                SignalLabMathOp.EnvelopeMax);
            SelfTestHost.Check(Math.Abs(max[0] - 2.0) < 1e-12 && Math.Abs(max[1] - 5.0) < 1e-12,
                "R544: envelope max picks the larger sample, sign preserved",
                "[-1,5] vs [2,0] -> [2.000, 5.000]");

            bool mismatchNamed = false;
            string mismatchText = "";
            try
            {
                SignalLabDacPlanner.ComputeMath(new double[3], new double[2], SignalLabMathOp.Sum);
            }
            catch (ArgumentException ex)
            {
                mismatchText = ex.Message;
                mismatchNamed = ex.Message.Contains("A=3") && ex.Message.Contains("B=2");
            }
            SelfTestHost.Check(mismatchNamed,
                "R544: an unmatched tail is refused by name, never zero-filled",
                mismatchText);

            bool nullRefused = false;
            try { SignalLabDacPlanner.ComputeMath(null, new double[2], SignalLabMathOp.Sum); }
            catch (ArgumentNullException) { nullRefused = true; }
            SelfTestHost.Check(nullRefused,
                "R544: a missing channel is refused, not treated as silence",
                "null A -> ArgumentNullException");

            double[] empty = SignalLabDacPlanner.ComputeMath(new double[0], new double[0], SignalLabMathOp.Multiply);
            SelfTestHost.Check(empty != null && empty.Length == 0,
                "R544: an empty pair yields an empty result instead of a phantom sample",
                "length " + (empty == null ? -1 : empty.Length));
        }
    }
}
