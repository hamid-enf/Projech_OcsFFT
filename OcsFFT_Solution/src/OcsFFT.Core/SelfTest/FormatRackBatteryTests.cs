// R563: the formatter, the rate counter and the output rack battery.
using System;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class FormatRackBatteryTests
    {
        public static void Run()
        {
            SelfTest.Section("Format, counter and rack battery (R563)");

            SelfTest.Check(Format.Bytes(1023) == "1023 B",
                "R563: one byte below a kilobyte stays a plain count", "1023 B");
            SelfTest.Check(Format.Bytes(1024).EndsWith(" kB") && Format.Bytes(1024).StartsWith("1"),
                "R563: 1024 bytes roll into the kB unit", Format.Bytes(1024));
            SelfTest.Check(Format.Bytes(1024L * 1024L * 1024L).EndsWith(" GB"),
                "R563: a gigabyte keeps its unit", Format.Bytes(1024L * 1024L * 1024L));
            SelfTest.Check(Format.Bytes(0) == "0 B" && Format.Bytes(-1) == "0 B",
                "R563: zero and negative bytes read zero", "0 B twice");
            SelfTest.Check(Format.Rate(0.0) == "0 B/s" && Format.Rate(1024.0).EndsWith(" kB/s"),
                "R563: a rate is the byte formatter plus a per-second suffix", "0 B/s and one kB/s");
            SelfTest.Check(Format.Points(1000) == "1 k" && Format.Points(1001) == "1001",
                "R563: only whole thousands become k", "1 k and 1001");
            SelfTest.Check(Format.Points(1000000) == "1 M" && Format.Points(1000001) == "1000001",
                "R563: only whole millions become M", "1 M and 1000001");
            SelfTest.Check(Format.Points(2500000) == "2500 k",
                "R563: a half million falls back to k, not to a rounded M", Format.Points(2500000));

            var counter = new RateCounter();
            counter.Add(10); counter.Add(20); counter.Add(30);
            SelfTest.Check(counter.Total == 60, "R563: the counter totals three adds", "Total 60");
            counter.Reset();
            SelfTest.Check(counter.Total == 0 && counter.RatePerSecond() == 0.0,
                "R563: Reset clears the total and the window", "0 and 0.0");
            counter.Add(4096);
            SelfTest.Check(counter.Total == 4096 && counter.RatePerSecond() >= 0.0,
                "R563: one add after a reset is its own window", "Total 4096");

            OutputLineConfig[] configs = OutputRack.DefaultConfigs();
            SelfTest.Check(configs.Length == ChannelCatalog.DigitalOutputCount,
                "R563: the default rack has one line per digital output",
                "length " + configs.Length);
            bool noNulls = true;
            foreach (OutputLineConfig c in configs) if (c == null) noNulls = false;
            SelfTest.Check(noNulls, "R563: every default line config exists", "no null entries");

            var idle = new OutputRack(10000.0, configs);
            uint[] idleWords = idle.GenerateWords(16);
            bool idleZero = idleWords.Length == 16;
            foreach (uint w in idleWords) if (w != 0) idleZero = false;
            SelfTest.Check(idleZero, "R563: a default rack drives every line low", "16 zero words");

            OutputLineConfig[] all = OutputRack.DefaultConfigs();
            for (int i = 0; i < all.Length; i++) all[i].LatchLevel = true;
            var full = new OutputRack(10000.0, all);
            uint[] fullWords = full.GenerateWords(4);
            uint mask = all.Length >= 32 ? 0xffffffffu : ((1u << all.Length) - 1u);
            bool fullBits = fullWords.Length == 4;
            foreach (uint w in fullWords) if (w != mask) fullBits = false;
            SelfTest.Check(fullBits, "R563: all latched lines set the whole output mask",
                "mask " + mask.ToString("X"));

            OutputLineConfig[] pair = OutputRack.DefaultConfigs();
            pair[1].LatchLevel = true;
            pair[3].LatchLevel = true;
            var two = new OutputRack(10000.0, pair);
            uint[] twoWords = two.GenerateWords(3);
            bool twoBits = twoWords.Length == 3;
            foreach (uint w in twoWords) if (w != 10u) twoBits = false;
            SelfTest.Check(twoBits, "R563: lines one and three make the word ten", "0b1010 everywhere");

            SelfTest.Check(two.WordsEmitted == 3,
                "R563: the rack counts the words it emitted", "3 words");
            two.GenerateWords(7);
            SelfTest.Check(two.WordsEmitted == 10,
                "R563: the count adds across calls", "10 after two calls");
            two.Reset();
            SelfTest.Check(two.WordsEmitted == 0, "R563: Reset rewinds the word count", "0");

            bool negativeRefused = false;
            try { two.GenerateWords(-2); }
            catch (ArgumentOutOfRangeException) { negativeRefused = true; }
            SelfTest.Check(negativeRefused, "R563: a negative word count is refused", "-2 -> refused");
            SelfTest.Check(two.GenerateWords(0).Length == 0 && two.WordsEmitted == 0,
                "R563: zero words emits nothing and counts nothing", "empty array, count 0");

            SelfTest.Check(two.SampleRateHz == 10000.0,
                "R563: the rack reports the rate it was built with", "10000 Hz");

            var other = new OutputRack(48000.0, OutputRack.DefaultConfigs());
            SelfTest.Check(other.SampleRateHz == 48000.0 && other.GenerateWords(5).Length == 5,
                "R563: a faster rack still works", "48000 Hz, five words");
        }
    }
}
