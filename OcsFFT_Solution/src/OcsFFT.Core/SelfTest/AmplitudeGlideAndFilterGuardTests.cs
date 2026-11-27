// R550: the amplitude glide (R220) and the filter's own boundary refusals.
// Numbers only — no DAC rail, no analog path.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class AmplitudeGlideAndFilterGuardTests
    {
        private const double Fs = 10000.0;

        public static void Run()
        {
            SelfTestHost.Section("Amplitude glide and filter guards (R550)");

            var constant = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 2.0, 0.0, SweepMode.Linear,
                double.NaN);
            SelfTestHost.Check(constant.AmplitudeAt(0.0) == 2.0 && constant.AmplitudeAt(0.05) == 2.0
                    && constant.AmplitudeAt(0.1) == 2.0,
                "R550: a NaN amplitude end keeps the level flat everywhere",
                "2.000 at t = 0, T/2 and T");

            var glide = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 1.0, 0.0, SweepMode.Linear, 3.0);
            SelfTestHost.Check(Math.Abs(glide.AmplitudeAt(0.0) - 1.0) < 1e-12
                    && Math.Abs(glide.AmplitudeAt(0.05) - 2.0) < 1e-12
                    && Math.Abs(glide.AmplitudeAt(0.1) - 3.0) < 1e-12,
                "R550: the glide is linear in volts, 1 -> 2 -> 3 across the period",
                "t=0 1.000, t=T/2 2.000, t=T 3.000 (no wrap at T)");

            var folded = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 1.0, 0.0, SweepMode.Linear,
                3.0, true);
            SelfTestHost.Check(Math.Abs(folded.AmplitudeAt(0.05) - 3.0) < 1e-12
                    && Math.Abs(folded.AmplitudeAt(0.1) - 1.0) < 1e-12
                    && Math.Abs(folded.AmplitudeAt(0.0) - 1.0) < 1e-12,
                "R550: the bidirectional sweep peaks at T/2 and returns home at T",
                "t=0 1.000, T/2 3.000, T 1.000");

            double past = folded.AmplitudeAt(0.15);
            SelfTestHost.Check(past >= 1.0 - 1e-12 && past <= 3.0 + 1e-12,
                "R550: past the period the bidirectional glide stays inside its own levels",
                "t=1.5T " + past.ToString("F6") + " inside [1, 3]");

            var neg = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 2.0, 0.0, SweepMode.Linear, -2.0);
            SelfTestHost.Check(Math.Abs(neg.AmplitudeAt(0.1) + 2.0) < 1e-12,
                "R550: a negative amplitude end glides through zero to the negative level",
                "t=T -2.000, t=T/2 " + neg.AmplitudeAt(0.05).ToString("F6"));

            var noise = new SignalGenerator(Fs, null, 0.1, 0.0, 7);

            bool nullRefused = false;
            try { new FilteredSource(null, 100.0); }
            catch (ArgumentNullException) { nullRefused = true; }
            SelfTestHost.Check(nullRefused,
                "R550: a filter without an inner source is refused", "null inner -> ArgumentNullException");

            bool nanRefused = false, zeroRefused = false, negativeRefused = false;
            try { new FilteredSource(noise, double.NaN); } catch (ArgumentOutOfRangeException) { nanRefused = true; }
            try { new FilteredSource(noise, 0.0); } catch (ArgumentOutOfRangeException) { zeroRefused = true; }
            try { new FilteredSource(noise, -500.0); } catch (ArgumentOutOfRangeException) { negativeRefused = true; }
            SelfTestHost.Check(nanRefused && zeroRefused && negativeRefused,
                "R550: a NaN, zero or negative cutoff is refused by the filter itself",
                "NaN, 0 and -500 all throw ArgumentOutOfRangeException");

            var wide = new FilteredSource(noise, Fs / 2.0 + 1.0);
            SelfTestHost.Check(wide.IsPassthrough,
                "R550: a cutoff above Nyquist is still a clean passthrough",
                "cutoff 5001 Hz at fs 10000 -> IsPassthrough");

            var edge = new FilteredSource(noise, 1e-6);
            double[] edgeSamples = edge.Generate(2000);
            double edgePeak = 0.0;
            foreach (double v in edgeSamples) if (Math.Abs(v) > edgePeak) edgePeak = Math.Abs(v);
            SelfTestHost.Check(edgeSamples.Length == 2000 && !double.IsNaN(edgePeak) && edgePeak < 0.2,
                "R550: a cutoff near DC stays finite instead of exploding or going NaN",
                "peak " + edgePeak.ToString("F6") + " over 2000 samples at 1e-6 Hz cutoff");
        }
    }
}
