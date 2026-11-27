// R557: the status-bar rate counter and the digital output rack. Arithmetic
// and bus words only — no board, no pin, no load.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class RateCounterAndOutputRackTests
    {
        public static void Run()
        {
            SelfTestHost.Section("Rate counter and output rack (R557)");

            var counter = new RateCounter();
            counter.Add(100);
            counter.Add(250);
            SelfTestHost.Check(counter.Total == 350,
                "R557: the byte counter adds what it is given",
                "100 + 250 -> Total 350");

            SelfTestHost.Check(counter.RatePerSecond() >= 0.0 && !double.IsNaN(counter.RatePerSecond())
                    && !double.IsInfinity(counter.RatePerSecond()),
                "R557: the windowed rate is always a finite, non-negative number",
                "rate " + counter.RatePerSecond().ToString("F1") + " B/s");

            counter.Reset();
            SelfTestHost.Check(counter.Total == 0 && counter.RatePerSecond() == 0.0,
                "R557: Reset() clears both the total and the window",
                "Total 0, rate 0.0");

            counter.Add(0);
            SelfTestHost.Check(counter.Total == 0,
                "R557: adding zero bytes changes nothing", "Total stays 0");

            OutputLineConfig[] configs = OutputRack.DefaultConfigs();
            bool noNulls = configs != null && configs.Length > 0;
            if (noNulls)
            {
                foreach (OutputLineConfig c in configs) if (c == null) noNulls = false;
            }
            SelfTestHost.Check(noNulls,
                "R557: the default rack configures every line, none missing",
                "length " + (configs == null ? -1 : configs.Length));

            var quiet = new OutputRack(10000.0, OutputRack.DefaultConfigs());
            uint[] zero = quiet.GenerateWords(8);
            bool allZero = zero.Length == 8;
            foreach (uint w in zero) if (w != 0) allZero = false;
            SelfTestHost.Check(allZero && quiet.SampleRateHz == 10000.0 && quiet.WordsEmitted == 8,
                "R557: a fresh rack drives every line low and counts its words",
                "8 words, all 0, WordsEmitted 8");

            OutputLineConfig[] latch = OutputRack.DefaultConfigs();
            latch[0].LatchLevel = true;
            latch[2].LatchLevel = true;
            var rack = new OutputRack(10000.0, latch);
            uint[] words = rack.GenerateWords(4);
            bool bits = words.Length == 4;
            foreach (uint w in words) if (w != 5u) bits = false;
            SelfTestHost.Check(bits,
                "R557: two latched lines set exactly their own bits, and nothing else",
                "lines 0 and 2 -> every word is 0b101");

            rack.Reset();
            SelfTestHost.Check(rack.WordsEmitted == 0,
                "R557: Reset() rewinds the emitted-word count", "WordsEmitted 0");

            bool negativeRefused = false;
            try { rack.GenerateWords(-1); }
            catch (ArgumentOutOfRangeException) { negativeRefused = true; }
            SelfTestHost.Check(negativeRefused && rack.GenerateWords(0).Length == 0,
                "R557: a negative count is refused and zero yields nothing",
                "-1 -> ArgumentOutOfRangeException, 0 -> empty");
        }
    }
}
