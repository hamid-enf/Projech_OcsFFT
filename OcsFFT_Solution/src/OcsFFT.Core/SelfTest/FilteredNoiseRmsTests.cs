// R547 (SL-10): the noise RMS is a DEFINED measurement — a fixed seed and a
// fixed window, before and after the filter. Software numbers only: no analog
// noise, no board, no DAC is measured here.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class FilteredNoiseRmsTests
    {
        private const double Fs = 10000.0;
        private const int Window = 100000;
        private const int SeedA = 4242;
        private const int SeedB = 99;

        private static SignalGenerator White(int seed)
        {
            return new SignalGenerator(Fs, null, 0.1, 0.0, seed);
        }

        private static double Rms(double[] x)
        {
            double e = 0.0;
            for (int i = 0; i < x.Length; i++) e += x[i] * x[i];
            return Math.Sqrt(e / x.Length);
        }

        private static bool Same(double[] a, double[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public static void Run()
        {
            SelfTestHost.Section("Filtered noise RMS, fixed seed and window (R547/SL-10)");

            double[] a1 = White(SeedA).Generate(Window);
            double[] a2 = White(SeedA).Generate(Window);
            SelfTestHost.Check(Same(a1, a2),
                "R547: one seed reproduces the same noise, sample for sample",
                "seed " + SeedA + ", " + Window + " samples, bit-identical");

            double[] b1 = White(SeedB).Generate(Window);
            SelfTestHost.Check(!Same(a1, b1),
                "R547: a different seed is a different waveform, not a renamed one",
                "seed " + SeedB + " differs from " + SeedA);

            var restart = White(SeedA);
            restart.Generate(1000);
            restart.Reset();
            SelfTestHost.Check(Same(restart.Generate(Window), a1),
                "R547: Reset() rewinds the noise exactly, so a window can be repeated",
                "after 1000 samples + Reset, the " + Window + "-sample window repeats");

            double whiteRms = Rms(a1);
            SelfTestHost.Check(whiteRms > 0.097 && whiteRms < 0.103,
                "R547: white RMS over the fixed 100k window lands on 0.1 within 3%",
                "rms " + whiteRms.ToString("F5") + " over " + Window + " samples");

            var passthrough = new FilteredSource(White(SeedA), Fs / 2.0);
            double[] flat = passthrough.Generate(Window);
            SelfTestHost.Check(passthrough.IsPassthrough && Same(flat, a1),
                "R547: a cutoff at Nyquist is an exact passthrough, not a near-copy",
                "IsPassthrough true, output == input bit for bit");

            var normFilter = new FilteredSource(White(SeedA), 1000.0, true);
            double[] filtNorm1 = normFilter.Generate(Window);
            double normRms = Rms(filtNorm1);
            SelfTestHost.Check(normRms > 0.09 && normRms < 0.11,
                "R547: the normalized low-pass keeps the 0.1 RMS over the same window",
                "rms " + normRms.ToString("F5") + " after 1 kHz low-pass (fs 10 kHz)");

            var rawFilter = new FilteredSource(White(SeedA), 1000.0);
            double rawRms = Rms(rawFilter.Generate(Window));
            SelfTestHost.Check(rawRms < 0.08 && rawRms > 0.01,
                "R547: the un-normalized low-pass really attenuates (it is not the same number)",
                "rms " + rawRms.ToString("F5") + " vs white " + whiteRms.ToString("F5"));

            var normFilter2 = new FilteredSource(White(SeedA), 1000.0, true);
            SelfTestHost.Check(Same(normFilter2.Generate(Window), filtNorm1),
                "R547: the filtered result is deterministic for a fixed seed and window",
                "two runs of the same filter agree bit for bit");
        }
    }
}
