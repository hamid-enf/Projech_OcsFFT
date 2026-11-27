// CAP-M4: synthetic MSO file and Live alignment time-grid regressions.
// These fixtures do not exercise real WPF, a board, or clock synchronization.
using System;
using System.IO;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class MsoTimebaseIntegrityTests
    {
        private static double[] Ramp(int count)
        {
            var samples = new double[count];
            for (int i = 0; i < count; i++) samples[i] = i;
            return samples;
        }

        private static uint[] Words(int count)
        {
            var words = new uint[count];
            for (int i = 0; i < count; i++) words[i] = (uint)i | ((i & 1) != 0 ? 0x8000u : 0u);
            return words;
        }

        private static UnifiedCapture FileSource(double analogRate, double digitalRate, int count)
        {
            var source = new UnifiedCapture { CreatedUtc = DateTime.UtcNow, SourceType = "synthetic/mso-timebase" };
            source.Analog.Add(new AnalogChannel { Name = "CH1", Samples = Ramp(count), SampleRateHz = analogRate });
            source.Digital.Add(new DigitalGroup { Name = "LA", Words = Words(count), LaneCount = 16, SampleRateHz = digitalRate });
            return source;
        }

        private static bool Same(byte[] left, byte[] right)
        {
            if (left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++) if (left[i] != right[i]) return false;
            return true;
        }

        private static void EqualRate(double rate, string label)
        {
            var analog = Ramp(2048);
            var digital = Words(2048);
            string note;
            bool good = true;
            string failure = "";
            try
            {
                MixedCapture result = MixedCapture.AlignStreams(new[] { analog }, rate, digital, rate, 16, 2048, out note);
                good = result.SampleCount == 2048 && result.SampleRateHz == rate && result.LaneCount == 16;
                for (int i = 0; good && i < result.SampleCount; i++)
                {
                    good = result.Analog[0][i] == i && result.Words[i] == digital[i]
                        && result.Level(15, i) == (i & 1) && analog[i] == i && digital[i] == WordsAt(i);
                    if (!good) failure = "index " + i + " analog=" + result.Analog[0][i] + " word=" + result.Words[i];
                }
                if (!good && failure.Length == 0) failure = "count/rate/lane mismatch";
            }
            catch (Exception ex) { good = false; failure = ex.GetType().Name + ": " + ex.Message; }
            SelfTestHost.Check(good, "CAP-M4: equal rates preserve every sample and D15 " + label, failure);
        }

        private static uint WordsAt(int index)
        {
            return (uint)index | ((index & 1) != 0 ? 0x8000u : 0u);
        }

        // Integer-valued rates give an independent long-arithmetic oracle.
        private static void IntegerRatio(int slow, int fast, bool analogIsFast)
        {
            double[] analog = Ramp(2048);
            uint[] digital = Words(2048);
            double aRate = analogIsFast ? fast : slow, dRate = analogIsFast ? slow : fast;
            bool good = true;
            string failure = "";
            try
            {
                string note;
                MixedCapture result = MixedCapture.AlignStreams(new[] { analog }, aRate, digital, dRate, 16, 2048, out note);
                good = result.SampleCount == 2048 && result.SampleRateHz == fast && result.LaneCount == 16;
                for (int i = 0; good && i < result.SampleCount; i++)
                {
                    long product = (long)i * slow;
                    int slowIndex = (int)(product / fast);
                    double slowPosition = (double)product / fast;
                    double expectedAnalog = analogIsFast ? i : slowPosition;
                    uint expectedWord = WordsAt(analogIsFast ? slowIndex : i);
                    good = Math.Abs(result.Analog[0][i] - expectedAnalog) <= 1e-10
                        && result.Words[i] == expectedWord && result.Level(15, i) == ((expectedWord & 0x8000u) == 0 ? 0 : 1);
                    if (!good) failure = "index " + i + " expected=" + expectedAnalog + "/" + expectedWord
                        + " actual=" + result.Analog[0][i] + "/" + result.Words[i];
                }
                if (!good && failure.Length == 0) failure = "count/rate/lane mismatch";
            }
            catch (Exception ex) { good = false; failure = ex.GetType().Name + ": " + ex.Message; }
            SelfTestHost.Check(good, "CAP-M4: exact integer-rate mapping " + slow + "/" + fast
                + (analogIsFast ? " fast analog" : " fast digital"), failure);
        }

        private static void Lengths(bool analogIsFast, int cap)
        {
            double[] analog = Ramp(analogIsFast ? 128 : 17);
            uint[] digital = Words(analogIsFast ? 17 : 128);
            string note;
            bool good = true; string failure = "";
            try
            {
                MixedCapture result = MixedCapture.AlignStreams(new[] { analog }, analogIsFast ? 5 : 3,
                    digital, analogIsFast ? 3 : 5, 16, cap, out note);
                int expected = Math.Min(Math.Max(16, cap), 28); // floor(17 * 5 / 3)
                good = result.SampleCount == expected && result.SampleRateHz == 5;
                for (int i = 0; good && i < result.SampleCount; i++)
                {
                    int slowIndex = i * 3 / 5;
                    double a = analogIsFast ? i : Math.Min(16.0, i * 3.0 / 5.0);
                    uint w = WordsAt(analogIsFast ? slowIndex : i);
                    good = Math.Abs(result.Analog[0][i] - a) <= 1e-12 && result.Words[i] == w;
                }
                if (!good) failure = "expected count " + expected + ", got " + result.SampleCount;
            }
            catch (Exception ex) { good = false; failure = ex.GetType().Name + ": " + ex.Message; }
            SelfTestHost.Check(good, "CAP-M4: shorter source and crop " + (analogIsFast ? "analog fast" : "digital fast")
                + " cap=" + cap, failure);
        }

        private static void BinaryBoundary(bool analogIsFast)
        {
            // In IEEE-754 doubles 3 * exact(0.3) is slightly less than exact(0.9).
            // At grid index 9, the slow source is therefore just below index 3.
            string note; bool good = true; string failure = "";
            try
            {
                MixedCapture result = MixedCapture.AlignStreams(new[] { Ramp(32) }, analogIsFast ? 0.9 : 0.3,
                    Words(32), analogIsFast ? 0.3 : 0.9, 16, 32, out note);
                good = result.SampleCount == 32 && result.Words[9] == WordsAt(analogIsFast ? 2 : 9)
                    && (analogIsFast ? result.Analog[0][9] == 9.0 : Math.Abs(result.Analog[0][9] - 3.0) <= 1e-14);
                if (!good) failure = "index 9 analog=" + result.Analog[0][9] + " word=" + result.Words[9];
            }
            catch (Exception ex) { good = false; failure = ex.GetType().Name + ": " + ex.Message; }
            SelfTestHost.Check(good, "CAP-M4: binary-double near-boundary " + (analogIsFast ? "slow digital" : "slow analog"), failure);
        }

        private static void WideRatioBoundary()
        {
            // These exact binary-double rates produce a denominator wider
            // than 64 bits. Tick 20171 is just BEFORE source index one even
            // though the ordinary floating ratio rounds the position to 1.
            const double slow = 1.6132152331867213, fast = 32540.164468609357;
            bool good = true; string failure = "";
            try
            {
                string note;
                MixedCapture view = MixedCapture.AlignStreams(new[] { Ramp(20173) }, fast,
                    Words(4), slow, 16, 20173, out note);
                good = view.SampleCount == 20173 && view.Words[20170] == WordsAt(0)
                    && view.Words[20171] == WordsAt(0) && view.Words[20172] == WordsAt(1);
                if (!good) failure = "words=" + view.Words[20170] + "/" + view.Words[20171] + "/" + view.Words[20172];
            }
            catch (Exception ex) { good = false; failure = ex.GetType().Name + ": " + ex.Message; }
            SelfTestHost.Check(good, "CAP-M4: wide ratio exact fallback does not advance a digital edge", failure);
        }

        private static void WideCursorCarry()
        {
            double slow = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(1.0) + 1);
            double fast = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(4096.0) - 1);
            bool good = true; string failure = "";
            try
            {
                string note;
                MixedCapture view = MixedCapture.AlignStreams(new[] { Ramp(4097) }, fast,
                    Words(2), slow, 16, 4097, out note);
                good = view.SampleCount == 4097 && view.Words[4095] == WordsAt(0) && view.Words[4096] == WordsAt(1);
                if (!good) failure = "words=" + view.Words[4095] + "/" + view.Words[4096];
            }
            catch (Exception ex) { good = false; failure = ex.GetType().Name + ": " + ex.Message; }
            SelfTestHost.Check(good, "CAP-M4: 64-bit remainder carry preserves the digital edge", failure);
        }

        private static void AdjacentRate(bool analogIsFast)
        {
            double faster = BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(1.0) + 1);
            string note; bool good = true; string failure = "";
            try
            {
                MixedCapture result = MixedCapture.AlignStreams(new[] { Ramp(32) }, analogIsFast ? faster : 1.0,
                    Words(32), analogIsFast ? 1.0 : faster, 16, 32, out note);
                good = result.Words[1] == WordsAt(analogIsFast ? 0 : 1)
                    && result.Words[15] == WordsAt(analogIsFast ? 14 : 15);
                if (!good) failure = "word 1=" + result.Words[1] + ", word 15=" + result.Words[15];
            }
            catch (Exception ex) { good = false; failure = ex.GetType().Name + ": " + ex.Message; }
            SelfTestHost.Check(good, "CAP-M4: adjacent distinct rates are not rounded equal " + (analogIsFast ? "slow digital" : "slow analog"), failure);
        }

        private static void TimeRange(double rate, int mode, bool shouldRefuse, string label)
        {
            double[][] analog = mode == 1 ? null : new[] { Ramp(32) };
            uint[] words = mode == 0 ? null : Words(32);
            bool refused = false, accepted = false; string failure = "";
            try
            {
                string note;
                MixedCapture result = MixedCapture.AlignStreams(analog, analog == null ? 0 : rate,
                    words, words == null ? 0 : rate, 16, 32, out note);
                accepted = result.SampleCount == 32 && !double.IsInfinity(result.SampleCount / result.SampleRateHz);
            }
            catch (Exception ex)
            {
                refused = ex.Message.IndexOf("time", StringComparison.OrdinalIgnoreCase) >= 0;
                failure = ex.GetType().Name + ": " + ex.Message;
            }
            SelfTestHost.Check(shouldRefuse ? refused : accepted,
                "CAP-M4: " + label + " " + (mode == 0 ? "analog" : mode == 1 ? "digital" : "mixed"), failure);
        }

        private static void InvalidRate(double bad, bool analogBad, string label)
        {
            string error = null;
            try { string note; MixedCapture.AlignStreams(new[] { Ramp(32) }, analogBad ? bad : 1000,
                    Words(32), analogBad ? 1000 : bad, 16, 32, out note); }
            catch (Exception ex) { error = ex.Message; }
            SelfTestHost.Check(error != null && error.IndexOf("sample rate", StringComparison.OrdinalIgnoreCase) >= 0,
                "CAP-M4: present stream with invalid sample rate is refused " + (analogBad ? "analog " : "digital ") + label,
                error ?? "accepted or silently substituted");
        }

        // CAP-M4 fast-path pins: synthetic values only, not physical clock sync.
        private static void InterpolatedChannels(int channels)
        {
            var rows = new double[channels][];
            for (int c = 0; c < channels; c++)
            {
                rows[c] = new double[4];
                for (int i = 0; i < rows[c].Length; i++) rows[c][i] = c * 16 + i * 2;
            }
            uint[] words = Words(8); string note;
            bool good = true; string failure = "";
            try
            {
                MixedCapture view = MixedCapture.AlignStreams(rows, 1000, words, 2000, 16, 8, out note);
                good = view.SampleCount == 8 && view.AnalogChannelCount == channels && view.LaneCount == 16;
                for (int c = 0; good && c < channels; c++)
                {
                    for (int i = 0; i < 8; i++)
                    {
                        double expected = c * 16 + Math.Min(i, 6);
                        if (view.Analog[c][i] != expected || view.Words[i] != WordsAt(i))
                        {
                            good = false; failure = "channel " + c + " index " + i; break;
                        }
                    }
                    if (ReferenceEquals(view.Analog[c], rows[c]) || rows[c][3] != c * 16 + 6) good = false;
                }
                if (ReferenceEquals(view.Words, words)) good = false;
            }
            catch (Exception ex) { good = false; failure = ex.GetType().Name + ": " + ex.Message; }
            SelfTestHost.Check(good, "CAP-M4: faster digital interpolation preserves " + channels + " channels and D15", failure);
        }

        private static void NativeGridSignedZero(bool equal)
        {
            double negativeZero = BitConverter.Int64BitsToDouble(long.MinValue);
            double[] row = { negativeZero, -1.0, negativeZero, 1.0 };
            uint[] words = Words(4); string note; bool good = true; string failure = "";
            try
            {
                MixedCapture view = MixedCapture.AlignStreams(new[] { row }, 2000, words, equal ? 2000 : 1000, 16, 4, out note);
                good = view.SampleCount == 4 && BitConverter.DoubleToInt64Bits(view.Analog[0][0]) == long.MinValue
                    && BitConverter.DoubleToInt64Bits(view.Analog[0][2]) == 0L
                    && BitConverter.DoubleToInt64Bits(row[0]) == long.MinValue
                    && BitConverter.DoubleToInt64Bits(row[2]) == long.MinValue
                    && !ReferenceEquals(row, view.Analog[0]);
            }
            catch (Exception ex) { good = false; failure = ex.GetType().Name + ": " + ex.Message; }
            SelfTestHost.Check(good, "CAP-M4: native-grid interpolation preserves signed-zero arithmetic "
                + (equal ? "equal" : "analog fast"), failure);
        }

        private static void SlowAnalogOverflow()
        {
            double[] row = { double.MaxValue, -double.MaxValue }; string note;
            bool good = true; string failure = "";
            try
            {
                MixedCapture view = MixedCapture.AlignStreams(new[] { row }, 1000, Words(4), 2000, 16, 4, out note);
                good = view.SampleCount == 4 && view.Analog[0][0] == double.MaxValue
                    && view.Analog[0][1] == 0.0 && view.Analog[0][2] == -double.MaxValue
                    && view.Analog[0][3] == -double.MaxValue;
            }
            catch (Exception ex) { good = false; failure = ex.GetType().Name + ": " + ex.Message; }
            SelfTestHost.Check(good, "CAP-M4: faster digital uses finite convex interpolation on overflowing difference", failure);
        }

        private static void EqualWordsOwned()
        {
            uint[] words = { 0x80008001u, 0x0000ffffu, 0xffffffffu, 0x00010000u };
            uint[] before = (uint[])words.Clone(); string note;
            bool good = true; string failure = "";
            try
            {
                MixedCapture view = MixedCapture.AlignStreams(new[] { Ramp(4) }, 1000, words, 1000, 16, 4, out note);
                good = view.SampleCount == 4 && view.LaneCount == 16 && !ReferenceEquals(words, view.Words);
                for (int i = 0; good && i < 4; i++) good = view.Words[i] == before[i];
                view.Words[0] = 0;
                for (int i = 0; good && i < 4; i++) good = words[i] == before[i];
            }
            catch (Exception ex) { good = false; failure = ex.GetType().Name + ": " + ex.Message; }
            SelfTestHost.Check(good, "CAP-M4: equal-grid full digital words are copied into owned output", failure);
        }

        private static void FileCases(string dir)
        {
            string path = Path.Combine(dir, "equal-rate.enfcap");
            CaptureFile.SaveUnifiedNew(path, FileSource(1000, 1000, 2048));
            byte[] before = File.ReadAllBytes(path);
            bool good = true; string failure = "";
            try
            {
                string note;
                MixedCapture view = MixedCapture.FromUnified(CaptureFile.LoadUnifiedForMixedCapture(path), 2048, out note);
                good = view.SampleCount == 2048 && view.Analog[0][1001] == 1001.0
                    && view.Words[1001] == WordsAt(1001) && view.Level(15, 1001) == 1;
                if (!good) failure = "count=" + view.SampleCount + " sample/word=" + view.Analog[0][1001] + "/" + view.Words[1001];
            }
            catch (Exception ex) { good = false; failure = ex.GetType().Name + ": " + ex.Message; }
            SelfTestHost.Check(good && Same(before, File.ReadAllBytes(path)),
                "CAP-M4: file view preserves equal-rate index 1001 and source bytes", failure);

            string tooSlow = Path.Combine(dir, "tiny-rate.enfcap");
            CaptureFile.SaveUnifiedNew(tooSlow, FileSource(1e-307, 1e-307, 32));
            before = File.ReadAllBytes(tooSlow);
            string error = null; bool loaded = false;
            try
            {
                UnifiedCapture input = CaptureFile.LoadUnifiedForMixedCapture(tooSlow); loaded = true;
                string note; MixedCapture.FromUnified(input, 32, out note);
            }
            catch (Exception ex) { error = ex.Message; }
            SelfTestHost.Check(loaded && error != null && error.IndexOf("time", StringComparison.OrdinalIgnoreCase) >= 0
                && Same(before, File.ReadAllBytes(tooSlow)),
                "CAP-M4: file with an unrepresentable time span is refused unchanged", error ?? "accepted unexpectedly");
        }

        public static void Run()
        {
            SelfTestHost.Section("CAP-M4 MSO alignment and timebase integrity");
            string dir = Path.Combine(Path.GetTempPath(), "enf-mso-timebase-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(dir) || File.Exists(dir)) throw new IOException("Temporary fixture path already exists.");
            Directory.CreateDirectory(dir);
            try
            {
                foreach (double rate in new[] { 100.0, 1000.0, 48000.0, 100000.0, 1e6, 125e6, double.MaxValue, 4096.0 / double.MaxValue })
                    EqualRate(rate, rate.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                int[,] pairs = { { 25000, 100000 }, { 100, 1000 }, { 48000, 100000 }, { 44100, 48000 }, { 1000, 3000 }, { 3, 5 } };
                for (int i = 0; i < pairs.GetLength(0); i++)
                {
                    IntegerRatio(pairs[i, 0], pairs[i, 1], true);
                    IntegerRatio(pairs[i, 0], pairs[i, 1], false);
                }
                Lengths(true, 128); Lengths(false, 128); Lengths(true, 16); Lengths(false, 16);
                BinaryBoundary(true); BinaryBoundary(false); AdjacentRate(true); AdjacentRate(false); WideRatioBoundary(); WideCursorCarry();
                for (int channels = 1; channels <= 4; channels++) InterpolatedChannels(channels);
                NativeGridSignedZero(true); NativeGridSignedZero(false); SlowAnalogOverflow(); EqualWordsOwned();
                foreach (double rate in new[] { double.Epsilon, 1e-310, 1e-308 })
                    for (int mode = 0; mode < 3; mode++) TimeRange(rate, mode, true, "time span outside finite range");
                for (int mode = 0; mode < 3; mode++) TimeRange(64.0 / double.MaxValue, mode, false, "finite boundary time span remains usable");
                foreach (double rate in new[] { 0.0, -1.0, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
                {
                    InvalidRate(rate, true, rate.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    InvalidRate(rate, false, rate.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                FileCases(dir);
            }
            finally
            {
                try { Directory.Delete(dir, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
