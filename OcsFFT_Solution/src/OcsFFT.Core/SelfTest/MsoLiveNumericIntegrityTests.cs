// CAP-M6: numeric checks for synthetic Live MSO alignment, not WPF or hardware.
// A valid result does not establish a common run, lossless capture or synchronization.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class MsoLiveNumericIntegrityTests
    {
        private static double[][] Rows(int count)
        {
            var rows = new[] { new double[count], new double[count] };
            for (int i = 0; i < count; i++)
            {
                rows[0][i] = -1.0 + i * 0.125;
                rows[1][i] = 2.0 - i * 0.0625;
            }
            return rows;
        }

        private static uint[] Words(int count)
        {
            var words = new uint[count];
            for (int i = 0; i < count; i++) words[i] = (uint)(i % 2 == 0 ? 0x8001 : 0x0002);
            return words;
        }

        private static bool Has(string value, string text)
        {
            return value != null && value.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool Finite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool Same(double[][] a, double[][] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int c = 0; c < a.Length; c++)
            {
                if (a[c].Length != b[c].Length) return false;
                for (int i = 0; i < a[c].Length; i++)
                    if (BitConverter.DoubleToInt64Bits(a[c][i]) != BitConverter.DoubleToInt64Bits(b[c][i])) return false;
            }
            return true;
        }

        private static double[][] Copy(double[][] source)
        {
            var copy = new double[source.Length][];
            for (int c = 0; c < source.Length; c++) copy[c] = (double[])source[c].Clone();
            return copy;
        }

        private static bool Try(double[][] analog, double analogRate, uint[] words, double digitalRate,
            int lanes, int limit, out MixedCapture result, out string note, out string reason)
        {
            return MsoLiveAlignmentGuard.TryAlign(analog, analogRate, words, digitalRate, lanes, limit,
                out result, out note, out reason);
        }

        private static void BadInput(double value, int channel, int position, bool mixed)
        {
            var source = Rows(32);
            source[channel][position] = value;
            var before = Copy(source);
            uint[] words = mixed ? Words(16) : null;
            MixedCapture candidate; string note, reason;
            bool ok = Try(source, 1000, words, 1000, 16, 16, out candidate, out note, out reason);
            SelfTestHost.Check(!ok && candidate == null && note == null && Has(reason, "finite")
                && Has(reason, "CH" + (channel + 1)) && Same(source, before)
                && (words == null || words[0] == 0x8001u),
                "CAP-M6: non-finite source refused before crop " + (mixed ? "mixed" : "scope")
                    + " CH" + (channel + 1) + " index " + position + " value " + value,
                "accepted=" + ok + " reason=" + reason);
        }

        private static void Magnitude(int count, bool negative, bool over)
        {
            double bound = 0.5 * Math.Sqrt(double.MaxValue / count);
            if (over) bound = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(bound) + 1L);
            double value = negative ? -bound : bound;
            var source = new[] { new double[count] };
            for (int i = 0; i < count; i++) source[0][i] = value;
            var before = Copy(source);
            MixedCapture candidate; string note, reason;
            bool ok = Try(source, 1000, null, 0, 0, count, out candidate, out note, out reason);
            bool valid = over
                ? !ok && candidate == null && note == null && Has(reason, "RMS")
                : ok && candidate != null && reason == null && Has(note, "comparator")
                    && candidate.SampleCount == count && candidate.Analog[0][count - 1] == value
                    && Finite(MixedCorrelationMath.Analyze(candidate, 0, 0, true).AnalogVrms);
            SelfTestHost.Check(valid && Same(source, before),
                "CAP-M6: aligned RMS bound " + count + (negative ? " negative" : " positive")
                    + (over ? " just above" : " inclusive"), "accepted=" + ok + " reason=" + reason);
        }

        private static void CorruptOutput(double value, int channel, int position)
        {
            var analog = Rows(16);
            var candidate = new MixedCapture(analog, Words(16), 1000, 16);
            analog[channel][position] = value;
            string reason;
            bool ok = MsoLiveAlignmentGuard.TryValidateAligned(candidate, out reason);
            SelfTestHost.Check(!ok && Has(reason, "finite") && Has(reason, "CH" + (channel + 1)),
                "CAP-M6: corrupt aligned output is refused CH" + (channel + 1)
                    + " index " + position + " value " + value, "reason=" + reason);
        }

        private static void InvalidRate(double rate, bool analogRate, string label)
        {
            MixedCapture candidate; string note, reason;
            bool ok = Try(analogRate ? Rows(16) : null, analogRate ? rate : 0,
                analogRate ? null : Words(16), analogRate ? 0 : rate, 1, 16,
                out candidate, out note, out reason);
            SelfTestHost.Check(!ok && candidate == null && note == null && reason != null,
                "CAP-M6: invalid " + (analogRate ? "analog" : "digital") + " timing is refused " + label,
                "accepted=" + ok + " reason=" + reason);
        }

        public static void Run()
        {
            SelfTestHost.Section("CAP-M6 Live MSO numeric integrity");
            MixedCapture candidate; string note, reason;
            var source = Rows(32); var before = Copy(source);
            bool ok = Try(source, 1000, null, 0, 0, 16, out candidate, out note, out reason);
            SelfTestHost.Check(ok && reason == null && candidate.SampleCount == 16 && candidate.AnalogChannelCount == 2
                && candidate.Analog[0][0] == source[0][16] && candidate.Analog[1][15] == source[1][31]
                && Has(note, "comparator") && Same(source, before),
                "CAP-M6: ordinary scope-only tail and input values are unchanged", "reason=" + reason);

            source = Rows(16); before = Copy(source); uint[] digital = Words(32); uint[] digitalBefore = (uint[])digital.Clone();
            ok = Try(source, 1000, digital, 2000, 16, 32, out candidate, out note, out reason);
            bool wordsUnchanged = true;
            for (int i = 0; i < digital.Length; i++) if (digital[i] != digitalBefore[i]) wordsUnchanged = false;
            SelfTestHost.Check(ok && reason == null && candidate.SampleCount == 32 && candidate.LaneCount == 16
                && candidate.Analog[0][1] == (source[0][0] + source[0][1]) * 0.5
                && candidate.Words[0] == 0x8001u && candidate.Words[1] == 0x0002u
                && Has(note, "aligned") && Same(source, before) && wordsUnchanged,
                "CAP-M6: ordinary mixed interpolation and 16-bit words are unchanged", "reason=" + reason);

            digital = Words(16);
            ok = Try(null, 0, digital, 1000, 7, 16, out candidate, out note, out reason);
            SelfTestHost.Check(ok && reason == null && candidate.LaneCount == 7 && candidate.SampleCount == 16
                && candidate.Analog[0][0] == 3.3 && candidate.Analog[0][1] == 0.0 && Has(note, "monitor"),
                "CAP-M6: digital-only monitor remains explicitly synthetic", "reason=" + reason);

            double[] invalid = { double.NaN, double.PositiveInfinity, double.NegativeInfinity };
            int[] positions = { 0, 15, 31 };
            for (int m = 0; m < 2; m++)
                for (int v = 0; v < invalid.Length; v++)
                    for (int c = 0; c < 2; c++)
                        for (int i = 0; i < positions.Length; i++) BadInput(invalid[v], c, positions[i], m != 0);

            for (int v = 0; v < invalid.Length; v++)
                for (int c = 0; c < 2; c++)
                    for (int end = 0; end < 2; end++) CorruptOutput(invalid[v], c, end == 0 ? 0 : 15);

            int[] counts = { 16, 32, 1024 };
            for (int i = 0; i < counts.Length; i++)
                for (int sign = 0; sign < 2; sign++)
                    for (int over = 0; over < 2; over++) Magnitude(counts[i], sign != 0, over != 0);

            source = Rows(32); source[0][0] = double.MaxValue; before = Copy(source);
            ok = Try(source, 1000, null, 0, 0, 16, out candidate, out note, out reason);
            SelfTestHost.Check(ok && candidate.SampleCount == 16 && candidate.Analog[0][0] == source[0][16]
                && Same(source, before), "CAP-M6: finite unused extreme is not confused with a displayed sample", "reason=" + reason);

            source = Rows(16); source[1][7] = -1e200; before = Copy(source);
            ok = Try(source, 1000, Words(16), 1000, 16, 16, out candidate, out note, out reason);
            SelfTestHost.Check(!ok && candidate == null && note == null && Has(reason, "RMS") && Same(source, before),
                "CAP-M6: excessive finite magnitude in mixed output is refused", "reason=" + reason);

            source = new[] { new[] { -1e150, 1e150, -1e150, 1e150, -1e150, 1e150, -1e150, 1e150,
                -1e150, 1e150, -1e150, 1e150, -1e150, 1e150, -1e150, 1e150 } };
            ok = Try(source, 1000, Words(32), 2000, 16, 32, out candidate, out note, out reason);
            SelfTestHost.Check(ok && candidate.Analog[0][1] == 0.0 && Finite(MixedCorrelationMath.Analyze(candidate, 0, 0, true).AnalogVrms),
                "CAP-M6: large but safe opposite endpoints interpolate without non-finite RMS", "reason=" + reason);

            InvalidRate(0, true, "zero"); InvalidRate(-1, true, "negative");
            InvalidRate(double.NaN, true, "NaN"); InvalidRate(double.PositiveInfinity, true, "infinity");
            InvalidRate(double.Epsilon, true, "unrepresentable span");
            InvalidRate(0, false, "zero"); InvalidRate(-1, false, "negative");
            InvalidRate(double.NaN, false, "NaN"); InvalidRate(double.PositiveInfinity, false, "infinity");
            InvalidRate(double.Epsilon, false, "unrepresentable span");

            ok = Try(new[] { (double[])null, new double[16] }, 1000, Words(16), 1000, 16, 16,
                out candidate, out note, out reason);
            SelfTestHost.Check(!ok && candidate == null && note == null && Has(reason, "CH1"),
                "CAP-M6: sparse analog cannot become a digital-only result", "reason=" + reason);
            ok = Try(new[] { new double[16], new double[15] }, 1000, Words(16), 1000, 16, 16,
                out candidate, out note, out reason);
            SelfTestHost.Check(!ok && candidate == null && note == null && Has(reason, "length"),
                "CAP-M6: unequal source rows cannot be silently truncated", "reason=" + reason);
            ok = Try(new[] { (double[])null, new double[0] }, 0, Words(16), 1000, 7, 16,
                out candidate, out note, out reason);
            SelfTestHost.Check(ok && candidate.LaneCount == 7 && Has(note, "monitor"),
                "CAP-M6: genuinely empty tap can still show a digital monitor", "reason=" + reason);
            ok = Try(null, 0, null, 0, 1, 16, out candidate, out note, out reason);
            SelfTestHost.Check(!ok && candidate == null && note == null && reason != null,
                "CAP-M6: no data cannot create a new view", "reason=" + reason);
        }
    }
}
