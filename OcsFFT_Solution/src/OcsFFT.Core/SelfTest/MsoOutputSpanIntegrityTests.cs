using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    /// <summary>CAP-M8: single-shot relative span, not WPF or hardware.</summary>
    internal static class MsoOutputSpanIntegrityTests
    {
        private static void Plan(int words, double digitalHz, double analogHz,
            int expected, bool expectCap, string label)
        {
            int samples; bool capped; string reason;
            bool ok = MsoOutputSpanPlanner.TryPlanSingleShot(words, digitalHz, analogHz,
                out samples, out capped, out reason);
            SelfTestHost.Check(ok && samples == expected && capped == expectCap && reason == null,
                "CAP-M8: " + label, "accepted=" + ok + " samples=" + samples
                    + " capped=" + capped + " reason=" + reason);
        }

        private static void Reject(int words, double digitalHz, double analogHz, string label)
        {
            int samples; bool capped; string reason;
            bool ok = MsoOutputSpanPlanner.TryPlanSingleShot(words, digitalHz, analogHz,
                out samples, out capped, out reason);
            SelfTestHost.Check(!ok && samples == 0 && !capped && !string.IsNullOrEmpty(reason),
                "CAP-M8: " + label, "accepted=" + ok + " samples=" + samples + " reason=" + reason);
        }

        private static void Aligned(int wordsCount, int analogCount, double digitalHz, double analogHz,
            int expected, string label)
        {
            uint[] words = new uint[wordsCount];
            double[] row = new double[analogCount];
            for (int i = 0; i < words.Length; i++) words[i] = (uint)i;
            for (int i = 0; i < row.Length; i++) row[i] = 10.0 + i;
            int limit; bool capped; string alignmentReason = null; string alignmentNote = null;
            bool plan = MsoOutputSpanPlanner.TryPlanSingleShot(wordsCount, digitalHz, analogHz,
                out limit, out capped, out alignmentReason);
            MixedCapture capture = null;
            bool ok = plan && MsoLiveAlignmentGuard.TryAlign(new[] { row }, analogHz, words,
                digitalHz, 1, limit, out capture, out alignmentNote, out alignmentReason);
            SelfTestHost.Check(ok && capture.SampleCount == expected && !capped,
                "CAP-M8: " + label, "accepted=" + ok + " count="
                    + (capture == null ? -1 : capture.SampleCount) + " reason=" + alignmentReason);
            bool matches = ok && capture.SampleCount == expected;
            if (matches && analogHz >= digitalHz)
            {
                for (int i = 0; i < expected; i++)
                {
                    // This one-ULP case has an exact index of i-1 for
                    // positive i; using a floating quotient here could round
                    // back to i and defeat the boundary test.
                    double next = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(1000.0) + 1);
                    int index = digitalHz == 1000.0 && analogHz == next
                        ? (i == 0 ? 0 : i - 1)
                        : (int)Math.Floor(i * digitalHz / analogHz);
                    if (capture.Words[i] != words[index] || capture.Analog[0][i] != row[i])
                    {
                        matches = false; break;
                    }
                }
            }
            else if (matches)
            {
                for (int i = 0; i < expected; i++)
                    if (capture.Words[i] != words[i]) { matches = false; break; }
            }
            SelfTestHost.Check(matches && words[words.Length - 1] == (uint)(words.Length - 1)
                && row[row.Length - 1] == 10.0 + row.Length - 1,
                "CAP-M8: " + label + " values and inputs", "source or output mismatch");
        }

        public static void Run()
        {
            SelfTestHost.Section("CAP-M8 MSO single-shot output span");
            Plan(16, 1000, 2000, 32, false, "twice-rate output uses a 32-tick grid");
            Plan(16, 1000, 1500, 24, false, "three-halves-rate output");
            Plan(16, 3, 10, 53, false, "fractional grid span rounds down, not up");
            Plan(16, 1000, 500, 16, false, "slower analog preserves digital output grid");
            Plan(16, 1000, 1000, 16, false, "equal rates preserve digital output grid");
            Plan(1, 1000, 1001, 1, false, "one returned word and fractional grid below two ticks");
            Plan(3, 1000, 10000, 30, false, "three returned words project without a 16-word minimum");
            Plan(15, 1000, 2000, 30, false, "fifteen returned words project without a 16-word minimum");
            Plan(2000000, 1000, 2000, 4000000, false, "whole ticks exactly at allocation cap");
            Plan(2000001, 1000, 2000, 4000000, true, "whole ticks above allocation cap are reported");
            Plan(4000000, 1000, 1000, 4000000, false, "equal-rate count exactly at cap");
            Plan(int.MaxValue, 1000, 500, 4000000, true, "oversized returned words cap even for slower analog");
            Plan(16, double.Epsilon, double.MaxValue, 4000000, true, "extreme faster ratio caps before conversion");
            Plan(16, double.MaxValue, double.Epsilon, 16, false, "extreme slower ratio preserves digital grid");
            double next = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(1000.0) + 1);
            Plan(16, 1000, next, 16, false, "sub-tick remainder does not add a sample");
            Plan(4000000, 1000, next, 4000000, false,
                "fraction beyond cap but less than one whole tick is not a truncated tick");
            Plan(4000000, 1000, 1000.001, 4000000, true, "full tick beyond cap is reported");
            Reject(0, 1000, 2000, "zero returned words are refused");
            Reject(-1, 1000, 2000, "negative returned words are refused");
            double[] invalidRates = { 0, -1, double.NaN, double.PositiveInfinity, double.NegativeInfinity };
            for (int i = 0; i < invalidRates.Length; i++)
            {
                Reject(16, invalidRates[i], 1000, "invalid digital rate " + i);
                Reject(16, 1000, invalidRates[i], "invalid tap rate " + i);
            }

            Aligned(16, 32, 1000, 2000, 32, "twice-rate output values");
            Aligned(16, 24, 1000, 1500, 24, "rational output values");
            Aligned(3, 30, 1000, 10000, 30, "short board return output values");
            Aligned(16, 20, 1000, 2000, 20, "insufficient analog history is not invented");
            Aligned(16, 16, 1000, 500, 16, "slower analog retains the digital samples");
            Aligned(16, 16, 1000, next, 16, "fractional floor policy agrees with alignment");
        }
    }
}
