// R584: five fronts in one round — scope cursors, the waveform editor's table
// operations, the pattern table, the serial frame and the block continuation.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class FiveFrontBatteryTests
    {
        private static bool Same(double[] a, double[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public static void Run()
        {
            SelfTestHost.Section("Scope cursor math (R584)");

            SelfTestHost.Check(Math.Abs(CursorMath.DeltaSeconds(1.0, 3.5) - 2.5) < 1e-12,
                "R584: two cursors 2.5 s apart read 2.5 s", "2.500");
            SelfTestHost.Check(Math.Abs(Math.Abs(CursorMath.DeltaSeconds(3.5, 1.0)) - 2.5) < 1e-12,
                "R584: the same two cursors read the same magnitude in either order", "2.500 both ways");
            SelfTestHost.Check(Math.Abs(Math.Abs(CursorMath.DeltaVolts(0.5, -0.5)) - 1.0) < 1e-12,
                "R584: a volt apart reads one volt", "1.000");

            double[] ramp = { 0.0, 1.0, 2.0, 3.0 };
            double? mid = CursorMath.ValueAt(0.0, 1.0, ramp, 1.5);
            SelfTestHost.Check(mid.HasValue && Math.Abs(mid.Value - 1.5) < 1e-9,
                "R584: the cursor between samples reads the straight line",
                "1.500 at t 1.5");

            double? exact = CursorMath.ValueAt(0.0, 1.0, ramp, 2.0);
            SelfTestHost.Check(exact.HasValue && Math.Abs(exact.Value - 2.0) < 1e-12,
                "R584: the cursor on a sample reads that sample", "2.000");

            double? outside = CursorMath.ValueAt(0.0, 1.0, ramp, 9.0);
            SelfTestHost.Check(!outside.HasValue,
                "R584: a cursor outside the record has no value, not zero",
                "null beyond the last sample");

            SelfTestHost.Section("Waveform editor table operations (R584)");

            double[] table = { 1.0, 2.0, 3.0, 4.0 };
            SelfTestHost.Check(Same(ArbTableOps.Reverse(table), new[] { 4.0, 3.0, 2.0, 1.0 }),
                "R584: reverse turns the table around", "4 3 2 1");
            SelfTestHost.Check(Same(ArbTableOps.Reverse(ArbTableOps.Reverse(table)), table),
                "R584: reversing twice is the identity", "1 2 3 4");

            double[] rotated = ArbTableOps.Rotate(table, 1);
            double[] rotatedSorted = (double[])rotated.Clone();
            double[] tableSorted = (double[])table.Clone();
            Array.Sort(rotatedSorted);
            Array.Sort(tableSorted);
            SelfTestHost.Check(Same(rotatedSorted, tableSorted) && Same(ArbTableOps.Rotate(table, 0), table)
                    && Same(ArbTableOps.Rotate(table, table.Length), table),
                "R584: a rotation keeps every sample and zero or a full turn is the identity",
                "multiset preserved");

            double[] normalised = ArbTableOps.NormalizeToPeak(new[] { 0.5, -1.0 }, 2.0);
            double peak = 0.0;
            foreach (double v in normalised) if (Math.Abs(v) > peak) peak = Math.Abs(v);
            SelfTestHost.Check(Math.Abs(peak - 2.0) < 1e-9,
                "R584: normalising to a peak of two reaches that peak", "peak " + peak.ToString("F6"));

            bool silenceRefused = false;
            try { ArbTableOps.NormalizeToPeak(new double[8], 2.0); }
            catch (ArgumentException) { silenceRefused = true; }
            SelfTestHost.Check(silenceRefused,
                "R584: normalising an all-zero table is refused by name, not answered with NaN",
                "eight zeros -> ArgumentException");

            SelfTestHost.Check(ArbTableOps.Resample(table, 9).Length == 9,
                "R584: a resample answers the length it was asked for", "9 samples");
            SelfTestHost.Check(ArbTableOps.ResamplePeriodic(table, 8).Length == 8,
                "R584: the periodic resample answers too", "8 samples");

            double[] constant = { 2.0, 2.0, 2.0, 2.0 };
            double[] constantResampled = ArbTableOps.ResamplePeriodic(constant, 7);
            bool stillConstant = true;
            foreach (double v in constantResampled) if (Math.Abs(v - 2.0) > 1e-9) stillConstant = false;
            SelfTestHost.Check(stillConstant, "R584: resampling a constant table keeps it constant", "2.000 everywhere");

            SelfTestHost.Check(Same(ArbTableOps.ApplyChannel(table, 1.0, 0.0, false), table),
                "R584: the identity channel law returns the table unchanged", "1 2 3 4");

            double[] inverted = ArbTableOps.ApplyChannel(table, 1.0, 0.0, true);
            bool negated = true;
            for (int i = 0; i < table.Length; i++) if (Math.Abs(inverted[i] + table[i]) > 1e-12) negated = false;
            SelfTestHost.Check(negated, "R584: inverting the channel negates every sample", "-1 -2 -3 -4");

            double[] ranged = ArbTableOps.ApplyRange(table, -1.0, 1.0, false);
            bool inside = true;
            foreach (double v in ranged) if (v < -1.0 - 1e-9 || v > 1.0 + 1e-9) inside = false;
            SelfTestHost.Check(inside, "R584: a ranged channel keeps every sample inside its range",
                "four samples within plus or minus one");

            SelfTestHost.Section("Digital pattern table (R584)");

            uint[] counter = PatternTable.Counter(4);
            SelfTestHost.Check(counter.Length == 4 && counter[0] == 0u && counter[3] == 3u,
                "R584: a counter of four counts zero to three", "0 1 2 3");
            // R589 (the first bug CI ever caught, run #1): this witness was
            // written blind and was WRONG. It asserted Counter(0) returns an
            // empty array; PatternTable.Counter refuses count < 1 with
            // ArgumentException("The counter needs at least one state.") —
            // exactly as its sibling WalkingOne refuses 0 lanes. The product
            // is right and consistent; the test was the lie. Worse, the
            // uncaught throw ABORTED the whole R584 battery, so every check
            // below it had been silently skipped for rounds.
            SelfTestHost.CheckThrows<ArgumentException>(
                delegate { PatternTable.Counter(0); },
                "R589: a counter of zero states is REFUSED, not silently empty");

            uint[] walk = PatternTable.WalkingOne(3);
            SelfTestHost.Check(walk.Length == 3 && walk[0] == 1u && walk[1] == 2u && walk[2] == 4u,
                "R584: three walking-one lanes are one, two and four", "1 2 4");

            uint[] frame = SerialPattern.UartFrameWords(0x55, 4);
            bool hasLow = false, hasHigh = false;
            foreach (uint w in frame)
            {
                if (w == 0u) hasLow = true;
                if (w != 0u) hasHigh = true;
            }
            SelfTestHost.Check(frame.Length > 0 && hasLow && hasHigh,
                "R584: an idle-high UART frame carries both a start bit and its data",
                frame.Length + " words, low and high present");

            SelfTestHost.Section("Logic block continuation (R584)");

            ushort[] words = new ushort[100];
            for (int i = 0; i < 50; i++) words[i] = 0x0001;
            for (int i = 50; i < 100; i++) words[i] = 0x0002;

            int coveredAll;
            List<KeyValuePair<ushort, ushort>> all = LogicBlock.CompactMaskedPrefix(
                words, 0, words.Length, 0xFFFF, int.MaxValue, out coveredAll);
            SelfTestHost.Check(coveredAll == 100 && all.Count > 0,
                "R584: with room for every pair the whole block is covered",
                "covered " + coveredAll + ", pairs " + all.Count);

            int coveredOne;
            LogicBlock.CompactMaskedPrefix(words, 0, words.Length, 0xFFFF, 1, out coveredOne);
            SelfTestHost.Check(coveredOne > 0 && coveredOne < 100,
                "R584: one pair of room covers the first run only",
                "covered " + coveredOne + " of 100");

            bool nullRefused = false;
            try
            {
                int covered;
                LogicBlock.CompactMaskedPrefix(null, 0, 10, 0xFFFF, 4, out covered);
            }
            catch (ArgumentNullException) { nullRefused = true; }
            SelfTestHost.Check(nullRefused, "R584: a missing word array is refused",
                "null -> ArgumentNullException");
        }
    }
}
