// R559: the Signal Lab math battery — every operator, the identities that must
// hold, and the refusals. Numbers only.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class MathOpBatteryTests
    {
        private static readonly SignalLabMathOp[] All =
        {
            SignalLabMathOp.Sum, SignalLabMathOp.Subtract, SignalLabMathOp.Multiply,
            SignalLabMathOp.AmModulate, SignalLabMathOp.EnvelopeMax, SignalLabMathOp.SoftClipSum
        };

        private static double[] A { get { return new[] { 1.0, -2.0, 0.5, 0.0 }; } }
        private static double[] B { get { return new[] { 0.25, 4.0, -1.0, 3.0 }; } }

        public static void Run()
        {
            SelfTestHost.Section("Signal Lab math battery (R559)");

            double[] a = A, b = B;
            double[] sum = SignalLabDacPlanner.ComputeMath(a, b, SignalLabMathOp.Sum);
            SelfTestHost.Check(Math.Abs(sum[0] - 1.25) < 1e-12 && Math.Abs(sum[1] - 2.0) < 1e-12
                    && Math.Abs(sum[2] + 0.5) < 1e-12 && Math.Abs(sum[3] - 3.0) < 1e-12,
                "R559: sum is elementwise on all four samples", "1.250, 2.000, -0.500, 3.000");

            double[] diff = SignalLabDacPlanner.ComputeMath(a, b, SignalLabMathOp.Subtract);
            SelfTestHost.Check(Math.Abs(diff[1] + 6.0) < 1e-12 && Math.Abs(diff[3] + 3.0) < 1e-12,
                "R559: subtract keeps the sign of A minus B", "-6.000 and -3.000");

            double[] prod = SignalLabDacPlanner.ComputeMath(a, b, SignalLabMathOp.Multiply);
            SelfTestHost.Check(Math.Abs(prod[0] - 0.25) < 1e-12 && Math.Abs(prod[1] + 8.0) < 1e-12
                    && prod[3] == 0.0,
                "R559: multiply multiplies, and zero stays zero", "0.250, -8.000, 0.000");

            double[] am = SignalLabDacPlanner.ComputeMath(a, b, SignalLabMathOp.AmModulate);
            SelfTestHost.Check(Math.Abs(am[0] - 1.125) < 1e-12 && Math.Abs(am[1] + 6.0) < 1e-12
                    && Math.Abs(am[2] - 0.25) < 1e-12,
                "R559: AM is A times one plus half B, sample by sample", "1.125, -6.000, 0.250");

            double[] env = SignalLabDacPlanner.ComputeMath(a, b, SignalLabMathOp.EnvelopeMax);
            SelfTestHost.Check(Math.Abs(env[0] - 1.0) < 1e-12 && Math.Abs(env[1] - 4.0) < 1e-12
                    && Math.Abs(env[2] - 0.5) < 1e-12 && Math.Abs(env[3] - 3.0) < 1e-12,
                "R559: envelope max picks the larger magnitude-bearing sample", "1.000, 4.000, 0.500, 3.000");

            double[] clip = SignalLabDacPlanner.ComputeMath(a, b, SignalLabMathOp.SoftClipSum);
            SelfTestHost.Check(Math.Abs(clip[0] - 3.0 * Math.Tanh(1.25 / 3.0)) < 1e-12
                    && Math.Abs(clip[1] - 3.0 * Math.Tanh(2.0 / 3.0)) < 1e-12,
                "R559: soft clip is 3 tanh of the sum over 3", "matches the formula on two samples");

            bool lengthsKept = true;
            foreach (SignalLabMathOp op in All)
                if (SignalLabDacPlanner.ComputeMath(a, b, op).Length != a.Length) lengthsKept = false;
            SelfTestHost.Check(lengthsKept, "R559: every operator returns exactly the input length",
                "four samples in, four samples out, for all six operators");

            double[] zeros = new double[4];
            bool sumIdentity = true, mulZero = true, amIdentity = true;
            double[] s0 = SignalLabDacPlanner.ComputeMath(a, zeros, SignalLabMathOp.Sum);
            double[] m0 = SignalLabDacPlanner.ComputeMath(a, zeros, SignalLabMathOp.Multiply);
            double[] a0 = SignalLabDacPlanner.ComputeMath(a, zeros, SignalLabMathOp.AmModulate);
            for (int i = 0; i < 4; i++)
            {
                if (s0[i] != a[i]) sumIdentity = false;
                if (m0[i] != 0.0) mulZero = false;
                if (a0[i] != a[i]) amIdentity = false;
            }
            SelfTestHost.Check(sumIdentity && mulZero && amIdentity,
                "R559: B at zero leaves the sum and the AM untouched and zeroes the product",
                "sum == A, AM == A, product == 0");

            double[] negated = { -1.0, 2.0, -0.5, 0.0 };
            double[] cancelled = SignalLabDacPlanner.ComputeMath(a, negated, SignalLabMathOp.Sum);
            bool allZero = true;
            foreach (double v in cancelled) if (v != 0.0) allZero = false;
            SelfTestHost.Check(allZero, "R559: summing a signal with its negation is exactly zero",
                "A + (-A) -> 0.000 on every sample");

            double[] zeroDepth = { -2.0, -2.0, -2.0, -2.0 };
            double[] silent = SignalLabDacPlanner.ComputeMath(a, zeroDepth, SignalLabMathOp.AmModulate);
            bool silentAll = true;
            foreach (double v in silent) if (v != 0.0) silentAll = false;
            SelfTestHost.Check(silentAll, "R559: a modulation of minus two silences the carrier exactly",
                "A * (1 + 0.5 * -2) -> 0.000 everywhere");

            double[] big = { 1000.0, -1000.0, 1000.0, -1000.0 };
            double[] clipped = SignalLabDacPlanner.ComputeMath(big, big, SignalLabMathOp.SoftClipSum);
            bool bounded = true, odd = true;
            for (int i = 0; i < 4; i++)
            {
                if (Math.Abs(clipped[i]) > 3.0) bounded = false;
                if (i % 2 == 1 && Math.Abs(clipped[i] + clipped[i - 1]) > 1e-12) odd = false;
            }
            SelfTestHost.Check(bounded && odd,
                "R559: the soft clip never leaves plus or minus three and stays odd",
                "bounded by 3, f(-x) = -f(x)");

            double[] tinyA = { 1e-9 }, tinyB = { 1e-9 };
            double[] tiny = SignalLabDacPlanner.ComputeMath(tinyA, tinyB, SignalLabMathOp.SoftClipSum);
            SelfTestHost.Check(Math.Abs(tiny[0] - 2e-9) < 1e-18,
                "R559: for tiny inputs the soft clip is the plain sum, not a scaled one",
                "2e-9 in, 2e-9 out");

            double[] envFlip = SignalLabDacPlanner.ComputeMath(b, a, SignalLabMathOp.EnvelopeMax);
            bool commutative = true;
            for (int i = 0; i < 4; i++) if (envFlip[i] != env[i]) commutative = false;
            SelfTestHost.Check(commutative, "R559: envelope max does not care which channel is A",
                "A,B and B,A agree on all four samples");

            double[] longA = new double[1000], longB = new double[1000];
            for (int i = 0; i < 1000; i++) { longA[i] = i * 0.001; longB[i] = -i * 0.001; }
            double[] longSum = SignalLabDacPlanner.ComputeMath(longA, longB, SignalLabMathOp.Sum);
            bool longZero = longSum.Length == 1000;
            foreach (double v in longSum) if (v != 0.0) longZero = false;
            SelfTestHost.Check(longZero, "R559: a thousand-sample cancellation is still exact",
                "1000 samples, every one zero");

            double[] emptyA = new double[0], emptyB = new double[0];
            bool emptyOk = true;
            foreach (SignalLabMathOp op in All)
                if (SignalLabDacPlanner.ComputeMath(emptyA, emptyB, op).Length != 0) emptyOk = false;
            SelfTestHost.Check(emptyOk, "R559: empty pairs stay empty for all six operators",
                "zero in, zero out");

            int mismatches = 0;
            foreach (SignalLabMathOp op in All)
            {
                try { SignalLabDacPlanner.ComputeMath(new double[2], new double[3], op); }
                catch (ArgumentException) { mismatches++; }
            }
            SelfTestHost.Check(mismatches == 6, "R559: an unmatched tail is refused by every operator",
                "six for six raise ArgumentException");

            bool nullB = false;
            try { SignalLabDacPlanner.ComputeMath(new double[2], null, SignalLabMathOp.Sum); }
            catch (ArgumentNullException) { nullB = true; }
            SelfTestHost.Check(nullB, "R559: a missing B is refused, never read as silence",
                "null B -> ArgumentNullException");
        }
    }
}
