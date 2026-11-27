using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    /// <summary>CAP-M7: bounded MSO depth planning, not WPF or hardware.</summary>
    internal static class MsoDepthIntegrityTests
    {
        private static void Valid(string text, int mode, double rate, int expected, string label)
        {
            int depth; string reason;
            bool ok = MsoDepthPlanner.TryParse(text, mode, rate, out depth, out reason);
            SelfTestHost.Check(ok && depth == expected && reason == null,
                "CAP-M7: " + label, "accepted=" + ok + " depth=" + depth + " reason=" + reason);
        }

        private static void Invalid(string text, int mode, double rate, string label)
        {
            int depth; string reason;
            bool ok = MsoDepthPlanner.TryParse(text, mode, rate, out depth, out reason);
            SelfTestHost.Check(!ok && depth == 0 && !string.IsNullOrEmpty(reason),
                "CAP-M7: " + label, "accepted=" + ok + " depth=" + depth + " reason=" + reason);
        }

        private static void Tap(int depth, double digitalHz, double analogHz,
            int expected, bool expectCap, string label)
        {
            int samples; bool capped; string reason;
            bool ok = MsoDepthPlanner.TryPlanTapSamples(depth, digitalHz, analogHz,
                out samples, out capped, out reason);
            SelfTestHost.Check(ok && samples == expected && capped == expectCap && reason == null,
                "CAP-M7: " + label, "accepted=" + ok + " samples=" + samples
                    + " capped=" + capped + " reason=" + reason);
        }

        private static void BadTap(int depth, double digitalHz, double analogHz, string label)
        {
            int samples; bool capped; string reason;
            bool ok = MsoDepthPlanner.TryPlanTapSamples(depth, digitalHz, analogHz,
                out samples, out capped, out reason);
            SelfTestHost.Check(!ok && samples == 0 && !capped && !string.IsNullOrEmpty(reason),
                "CAP-M7: " + label, "accepted=" + ok + " samples=" + samples + " reason=" + reason);
        }

        public static void Run()
        {
            SelfTestHost.Section("CAP-M7 MSO depth planning");
            Valid("16", 0, 1000, 16, "minimum sample count");
            Valid("4000000", 0, 1000, 4000000, "maximum sample count");
            Valid(" 24576 ", 0, 1000, 24576, "sample text with surrounding spaces");
            Valid("16.5", 0, 1000, 16, "sample entry keeps midpoint-to-even rounding");
            Valid("17.5", 0, 1000, 18, "sample entry rounds another midpoint to even");
            Valid("0.025", 1, 1000000, 25000, "seconds use the requested clock");
            Valid("25", 2, 1000000, 25000, "milliseconds use the requested clock");
            Valid("0.0245", 1, 1000, 25, "duration midpoint rounds away from zero");
            Valid("1e-200", 1, 1000, 16, "short finite duration clamps to minimum");
            Valid("1e200", 1, 1e200, 4000000, "overflowing finite duration product clamps to maximum");
            Valid("16", 0, double.MaxValue, 16, "maximum finite rate has representable span");

            string[] bad = { null, "", "   ", "0", "-1", "NaN", "Infinity", "-Infinity", "1e9999", "1,5", "abc" };
            for (int mode = 0; mode <= 2; mode++)
                for (int i = 0; i < bad.Length; i++)
                    Invalid(bad[i], mode, 1000, "invalid depth is refused in mode " + mode + " case " + i);
            Invalid("15.999", 0, 1000, "sample count below range is refused, not preview-clamped");
            Invalid("4000000.1", 0, 1000, "sample count above range is refused, not preview-clamped");
            Invalid("1", -1, 1000, "missing unit is refused");
            Invalid("1", 3, 1000, "unknown unit is refused");
            Invalid("4.9406564584124654E-324", 2, 1000, "millisecond-to-seconds underflow is refused");
            double[] badRates = { 0.0, -1.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.Epsilon };
            for (int mode = 0; mode <= 2; mode++)
                for (int i = 0; i < badRates.Length; i++)
                    Invalid(mode == 0 ? "16" : "1", mode, badRates[i],
                        "bad rate or unrepresentable span refused in mode " + mode + " case " + i);

            double[] rates = { 3700, 48000, 1000000, 100000000, 1e16, 1e-100, double.MaxValue };
            int[] counts = { 16, 17, 24576, 1000000, 4000000 };
            for (int r = 0; r < rates.Length; r++)
            {
                for (int n = 0; n < counts.Length; n++)
                {
                    for (int mode = 0; mode <= 2; mode++)
                    {
                        string formatted, reason; int again = 0;
                        bool formattedOk = MsoDepthPlanner.TryFormat(counts[n], mode, rates[r], out formatted, out reason);
                        string parseReason = null;
                        bool parsed = formattedOk && MsoDepthPlanner.TryParse(formatted, mode, rates[r], out again, out parseReason);
                        if (!parsed) again = 0;
                        SelfTestHost.Check(parsed && again == counts[n] && formatted != "0",
                            "CAP-M7: unit round trip rate " + r + " count " + n + " mode " + mode,
                            "text=" + formatted + " depth=" + again + " reason=" + (reason ?? parseReason));
                    }
                }
            }
            string text, formatReason;
            bool formatOk = MsoDepthPlanner.TryFormat(16, 1, 100000000, out text, out formatReason);
            SelfTestHost.Check(formatOk && text != "0" && text.IndexOf("E", StringComparison.OrdinalIgnoreCase) >= 0,
                "CAP-M7: high-rate seconds remain nonzero in scientific notation", "text=" + text);
            formatOk = MsoDepthPlanner.TryFormat(4000000, 2, 1e-300, out text, out formatReason);
            SelfTestHost.Check(!formatOk && text == null && !string.IsNullOrEmpty(formatReason),
                "CAP-M7: unrepresentable target unit is refused", "text=" + text + " reason=" + formatReason);

            Tap(100, 1000, 1000, 100, false, "equal-rate tap request");
            Tap(100, 1000, 2000, 200, false, "twice-rate tap request");
            Tap(100, 1000, 500, 50, false, "half-rate tap request");
            Tap(100, 3, 2, 67, false, "slower tap count rounds upward");
            Tap(100, 3, 10, 334, false, "faster tap count rounds upward");
            Tap(16, 1000, 1, 16, false, "small tap request respects minimum");
            Tap(16, 1000, 2e12, 4000000, true, "huge tap request caps before int conversion");
            Tap(4000000, 1000, 1000, 4000000, false, "request exactly at cap is not reported truncated");
            double next = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(1000.0) + 1);
            double previous = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(1000.0) - 1);
            Tap(4000000, 1000, next, 4000000, true, "one-ulp rate increase above cap is reported");
            Tap(4000000, 1000, previous, 4000000, false, "one-ulp rate decrease below cap is not reported");
            Tap(17, double.MaxValue, double.Epsilon, 16, false, "extreme slower ratio cannot underflow the count");
            Tap(17, double.Epsilon, double.MaxValue, 4000000, true, "extreme faster ratio cannot overflow the count");
            BadTap(15, 1000, 1000, "too-small digital depth is refused");
            BadTap(4000001, 1000, 1000, "too-large digital depth is refused");
            for (int i = 0; i < badRates.Length - 1; i++)
            {
                BadTap(16, badRates[i], 1000, "invalid digital rate " + i);
                BadTap(16, 1000, badRates[i], "invalid tap rate " + i);
            }
        }
    }
}
