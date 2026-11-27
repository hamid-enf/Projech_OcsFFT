// R571 (SL-28): the DC offset's default, its round trip, and what it does to
// the samples. Software numbers only — no DAC, no rail, no board.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class DcOffsetContractTests
    {
        private const double Fs = 10000.0;

        public static void Run()
        {
            SelfTestHost.Section("DC offset default and samples (R571/SL-28)");

            SelfTestHost.Check(new SignalRecipe().DcOffset == 0.0,
                "R571: a fresh recipe starts at zero DC, not at a hidden offset",
                "DcOffset 0.000");

            var shifted = new SignalRecipe();
            shifted.DcOffset = 0.25;
            SignalRecipe restored = SignalRecipe.FromDict(shifted.ToDict());
            SelfTestHost.Check(Math.Abs(restored.DcOffset - 0.25) < 1e-12,
                "R571: the offset survives a dictionary round trip exactly",
                "0.250 in, 0.250 out");

            var bare = new SignalRecipe();
            bare.DcOffset = 0.9;
            Dictionary<string, object> dict = bare.ToDict();
            dict.Remove("dc_offset");
            SignalRecipe fromBare = SignalRecipe.FromDict(dict);
            SelfTestHost.Check(fromBare.DcOffset == 0.0,
                "R571: an old file without the key reads zero, never NaN",
                "missing dc_offset -> 0.000");

            var tone = new SignalGenerator(Fs, new[] { new Tone(1000.0, 1.0, 0.0) }, 0.0, 0.25, 7);
            double[] samples = tone.Generate(10000);
            double mean = 0.0;
            double min = double.MaxValue, max = double.MinValue;
            foreach (double v in samples)
            {
                mean += v;
                if (v < min) min = v;
                if (v > max) max = v;
            }
            mean /= samples.Length;
            SelfTestHost.Check(Math.Abs(mean - 0.25) < 1e-6,
                "R571: ten whole cycles carry the offset and nothing else in their mean",
                "mean " + mean.ToString("F6"));

            SelfTestHost.Check(Math.Abs((max - min) - 1.9021130325903071) < 1e-6,
                "R571: the offset moves the wave without changing its sampled peak to peak",
                "Vpp " + (max - min).ToString("F6") + " is two sin(36 degrees), the grid value");

            var dcOnly = new SignalGenerator(Fs, null, 0.0, 1.25, 7);
            bool flat = true;
            foreach (double v in dcOnly.Generate(500)) if (v != 1.25) flat = false;
            SelfTestHost.Check(flat, "R571: a source with no content is exactly the offset",
                "500 samples at 1.250");

            var negative = new SignalGenerator(Fs, new[] { new Tone(500.0, 1.0, 0.0) }, 0.0, -0.5, 7);
            double negativeMean = 0.0;
            double[] neg = negative.Generate(10000);
            foreach (double v in neg) negativeMean += v;
            negativeMean /= neg.Length;
            SelfTestHost.Check(Math.Abs(negativeMean + 0.5) < 1e-6,
                "R571: a negative offset is legal and lands where it says",
                "mean " + negativeMean.ToString("F6"));

            var noisy = new SignalGenerator(Fs, null, 0.1, 0.25, 11);
            double[] withOffset = noisy.Generate(20000);
            double energy = 0.0;
            foreach (double v in withOffset) energy += (v - 0.25) * (v - 0.25);
            double residual = Math.Sqrt(energy / withOffset.Length);
            SelfTestHost.Check(residual > 0.095 && residual < 0.105,
                "R571: removing the offset from noise restores the declared RMS",
                "residual rms " + residual.ToString("F5") + " from a 0.1 source");

            var sweeper = new SweepGenerator(Fs, 500.0, 1500.0, 0.1, 1.0, 0.25, SweepMode.Linear);
            double[] swept = sweeper.Generate(10000);
            double sweptMean = 0.0;
            foreach (double v in swept) sweptMean += v;
            sweptMean /= swept.Length;
            SelfTestHost.Check(Math.Abs(sweptMean - 0.25) < 0.02,
                "R571: a swept wave carries the same offset through the whole period",
                "mean " + sweptMean.ToString("F4") + " over ten periods");
        }
    }
}
