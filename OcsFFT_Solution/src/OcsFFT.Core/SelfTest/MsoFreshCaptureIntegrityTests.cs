using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    // Numeric count planning only: no hardware, WPF, feed epoch or timing proof.
    internal static class MsoFreshCaptureIntegrityTests
    {
        private static void Plan(int words, double digital, double analog,
            int expected, bool expectedCap, string name)
        {
            int samples; bool capped; string reason;
            bool ok = MsoDepthPlanner.TryPlanReturnedTapSamples(words, digital, analog,
                out samples, out capped, out reason);
            SelfTestHost.Check(ok && samples == expected && capped == expectedCap && reason == null,
                "CAP-M9: " + name, "accepted=" + ok + " samples=" + samples + " capped=" + capped + " reason=" + reason);
        }
        private static void Refuse(int words, double digital, double analog, string name)
        {
            int samples; bool capped; string reason;
            bool ok = MsoDepthPlanner.TryPlanReturnedTapSamples(words, digital, analog,
                out samples, out capped, out reason);
            SelfTestHost.Check(!ok && samples == 0 && !capped && !string.IsNullOrEmpty(reason),
                "CAP-M9: " + name, "invalid input was accepted or left incorrect outputs");
        }
        public static void Run()
        {
            SelfTestHost.Section("CAP-M9 fresh Scope Tap request planning");
            Plan(1, 1000, 1000, 16, false, "one returned word uses the view minimum");
            Plan(3, 1000, 10000, 30, false, "three returned words at ten times the rate");
            Plan(15, 1000, 2000, 30, false, "partial return below UI minimum");
            Plan(16, 1000, 2000, 32, false, "twice-rate relative request");
            Plan(16, 1000, 1500, 24, false, "three-halves-rate request");
            Plan(16, 3, 10, 54, false, "fractional request rounds up");
            Plan(16, 1000, 500, 16, false, "slower source retains the minimum");
            Plan(160, 1000, 500, 80, false, "slower source projects returned words");
            Plan(2000000, 1000, 2000, 4000000, false, "request exactly at cap");
            Plan(2000001, 1000, 2000, 4000000, true, "request above cap");
            Plan(4000000, 1000, 1000, 4000000, false, "equal rate at cap");
            Plan(int.MaxValue, 1000, 1000, 4000000, true, "unexpected oversized return caps safely");
            Plan(int.MaxValue, double.MaxValue, double.Epsilon, 16, false, "extreme slower ratio is bounded");
            Plan(1, double.Epsilon, double.MaxValue, 4000000, true, "extreme faster ratio caps before conversion");
            double next = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(1000.0) + 1);
            Plan(16, 1000, next, 17, false, "one-ULP faster rate rounds up");
            Plan(4000000, 1000, next, 4000000, true, "fraction above cap is reported");
            Plan(1, 1000, 10000, 16, false, "minimum follows the exact small projection");
            Plan(1, 1000, 20000, 20, false, "a partial return can exceed the minimum");
            Refuse(0, 1000, 1000, "zero returned words");
            Refuse(-1, 1000, 1000, "negative returned words");
            double[] invalid = { 0, -1, double.NaN, double.PositiveInfinity, double.NegativeInfinity };
            for (int i = 0; i < invalid.Length; i++)
            {
                Refuse(16, invalid[i], 1000, "invalid board rate " + i);
                Refuse(16, 1000, invalid[i], "invalid tap rate " + i);
            }
        }
    }
}
