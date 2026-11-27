// R548 (GPT-F10 family): the finite guards at the public numeric boundary.
// NaN, +-Infinity and the wrong sign are refused BEFORE any allocation, and
// the exception names the caller's own parameter. Pure arithmetic.
using System;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.Core
{
    internal static class NumericGuardContractTests
    {
        private static bool Refused(Action action, string expectedParam)
        {
            try { action(); }
            catch (ArgumentOutOfRangeException ex)
            {
                return ex.ParamName == expectedParam;
            }
            return false;
        }

        private static bool Message(string expected)
        {
            try
            {
                NumericGuard.PositiveFinite(0.0, "sampleRateHz", expected);
            }
            catch (ArgumentOutOfRangeException ex)
            {
                return ex.Message.Contains(expected);
            }
            return false;
        }

        public static void Run()
        {
            SelfTestHost.Section("Numeric boundary guards (R548)");

            bool accepted = true;
            try
            {
                NumericGuard.PositiveFinite(10000.0, "fs");
                NumericGuard.PositiveFinite(1e-9, "fs");
                NumericGuard.PositiveFinite(double.Epsilon, "fs");
            }
            catch (Exception) { accepted = false; }
            SelfTestHost.Check(accepted,
                "R548: a positive finite rate passes, down to the smallest double",
                "10000, 1e-9 and double.Epsilon accepted");

            SelfTestHost.Check(Refused(() => NumericGuard.PositiveFinite(0.0, "fs"), "fs"),
                "R548: a rate of exactly zero is not a rate", "0 -> ArgumentOutOfRangeException(fs)");
            SelfTestHost.Check(Refused(() => NumericGuard.PositiveFinite(-1.0, "fs"), "fs"),
                "R548: a negative rate is refused", "-1 -> fs");
            SelfTestHost.Check(Refused(() => NumericGuard.PositiveFinite(double.NaN, "fs"), "fs"),
                "R548: NaN is refused (NaN <= 0 is false, so the old guard let it through)", "NaN -> fs");
            SelfTestHost.Check(Refused(() => NumericGuard.PositiveFinite(double.PositiveInfinity, "fs"), "fs"),
                "R548: +Infinity is refused", "+Inf -> fs");
            SelfTestHost.Check(Refused(() => NumericGuard.PositiveFinite(double.NegativeInfinity, "fs"), "fs"),
                "R548: -Infinity is refused", "-Inf -> fs");

            SelfTestHost.Check(Message("my own wording"),
                "R548: a site keeps its own wording in the message",
                "the custom text survives inside the exception");

            bool nonNegative = true;
            try
            {
                NumericGuard.NonNegativeFinite(0.0, "foldHz");
                NumericGuard.NonNegativeFinite(5.0, "foldHz");
            }
            catch (Exception) { nonNegative = false; }
            SelfTestHost.Check(nonNegative,
                "R548: zero is legal in the non-negative family", "0 and 5 accepted");

            SelfTestHost.Check(Refused(() => NumericGuard.NonNegativeFinite(-0.0001, "foldHz"), "foldHz"),
                "R548: the non-negative family still refuses a negative", "-0.0001 -> foldHz");
            SelfTestHost.Check(Refused(() => NumericGuard.NonNegativeFinite(double.NaN, "foldHz"), "foldHz"),
                "R548: the non-negative family still refuses NaN", "NaN -> foldHz");
            SelfTestHost.Check(Refused(() => NumericGuard.NonNegativeFinite(double.PositiveInfinity, "foldHz"), "foldHz"),
                "R548: the non-negative family still refuses +Infinity", "+Inf -> foldHz");
        }
    }
}
