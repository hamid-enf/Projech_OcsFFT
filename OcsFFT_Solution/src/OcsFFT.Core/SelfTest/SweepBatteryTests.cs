// R560: the sweep battery — origin, chunking, reset, period, envelope. Numbers.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class SweepBatteryTests
    {
        private const double Fs = 10000.0;

        private static bool Same(double[] x, double[] y)
        {
            if (x.Length != y.Length) return false;
            for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
            return true;
        }

        public static void Run()
        {
            SelfTestHost.Section("Sweep battery (R560)");

            double step = 2.0 * Math.PI * 1000.0 / Fs;
            var one = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 1.0, 0.0, SweepMode.Linear);
            double[] full = one.Generate(200);

            var chunked = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 1.0, 0.0, SweepMode.Linear);
            double[] c1 = chunked.Generate(80);
            double[] c2 = chunked.Generate(120);
            double[] joined = new double[200];
            Array.Copy(c1, 0, joined, 0, 80);
            Array.Copy(c2, 0, joined, 80, 120);
            SelfTestHost.Check(Same(full, joined),
                "R560: the same sweep in two chunks equals the sweep in one call",
                "80 + 120 samples reproduce 200 samples bit for bit");

            one.Reset();
            SelfTestHost.Check(Same(one.Generate(200), full),
                "R560: Reset rewinds the sweep exactly", "a repeat run matches the first");

            bool periodic = true;
            for (int i = 0; i + 10 < 200; i++)
                if (Math.Abs(full[i] - full[i + 10]) > 1e-9) periodic = false;
            SelfTestHost.Check(periodic,
                "R560: a constant 1 kHz sweep repeats every ten samples at 10 kHz",
                "x[i] == x[i + 10] over 200 samples");

            SelfTestHost.Check(full[0] == Math.Sin(step),
                "R560: the legacy origin still starts one step ahead of zero",
                "s0 " + full[0].ToString("F9"));

            var loud = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 2.0, 0.0, SweepMode.Linear);
            double[] loudSamples = loud.Generate(200);
            double peak = 0.0;
            foreach (double v in loudSamples) if (Math.Abs(v) > peak) peak = Math.Abs(v);
            SelfTestHost.Check(peak > 1.9 && peak <= 2.0 + 1e-9,
                "R560: the amplitude is the peak, so 2.0 means a peak of two volts",
                "peak " + peak.ToString("F4"));

            var offset = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 1.0, 0.5, SweepMode.Linear);
            double[] offSamples = offset.Generate(200);
            double mean = 0.0;
            foreach (double v in offSamples) mean += v;
            mean /= offSamples.Length;
            SelfTestHost.Check(Math.Abs(mean - 0.5) < 0.02,
                "R560: a DC offset of 0.5 raises the mean to 0.5", "mean " + mean.ToString("F4"));

            var glide = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 1.0, 0.0, SweepMode.Linear, 3.0);
            SelfTestHost.Check(Math.Abs(glide.AmplitudeAt(0.0) - 1.0) < 1e-12
                    && Math.Abs(glide.AmplitudeAt(0.025) - 1.5) < 1e-12
                    && Math.Abs(glide.AmplitudeAt(0.05) - 2.0) < 1e-12
                    && Math.Abs(glide.AmplitudeAt(0.1) - 3.0) < 1e-12,
                "R560: the amplitude glide is linear in volts at every quarter",
                "1.000, 1.500, 2.000, 3.000");

            double[] glideSamples = glide.Generate(1000);
            double early = 0.0, late = 0.0;
            for (int i = 0; i < 1000; i++)
            {
                if (i < 100) early = Math.Max(early, Math.Abs(glideSamples[i]));
                if (i >= 900) late = Math.Max(late, Math.Abs(glideSamples[i]));
            }
            SelfTestHost.Check(late > early * 1.5,
                "R560: the generated samples follow the glide, the late window is louder",
                "early " + early.ToString("F3") + " late " + late.ToString("F3"));

            var folded = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 1.0, 0.0, SweepMode.Linear, 3.0, true);
            SelfTestHost.Check(Math.Abs(folded.AmplitudeAt(0.05) - 3.0) < 1e-12
                    && Math.Abs(folded.AmplitudeAt(0.1) - 1.0) < 1e-12,
                "R560: the bidirectional glide peaks at T/2 and comes home at T",
                "3.000 at T/2, 1.000 at T");

            var zeroPhase = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 1.0, 0.0, SweepMode.Linear,
                double.NaN, false, true);
            double[] zp = zeroPhase.Generate(3);
            SelfTestHost.Check(zp[0] == 0.0 && Math.Abs(zp[1] - Math.Sin(step)) < 1e-12,
                "R560: the zero-phase origin starts exactly at zero", "s0 0.000000000");

            var expo = new SweepGenerator(Fs, 200.0, 4000.0, 0.5, 1.0, 0.0, SweepMode.Exponential);
            double[] expoSamples = expo.Generate(4000);
            bool finite = true;
            double expoPeak = 0.0;
            foreach (double v in expoSamples)
            {
                if (double.IsNaN(v) || double.IsInfinity(v)) finite = false;
                if (Math.Abs(v) > expoPeak) expoPeak = Math.Abs(v);
            }
            SelfTestHost.Check(finite && expoPeak <= 1.0 + 1e-9,
                "R560: the exponential sweep stays finite and inside its amplitude",
                "peak " + expoPeak.ToString("F4"));

            int firstHalfCrossings = 0, secondHalfCrossings = 0;
            for (int i = 1; i < 4000; i++)
            {
                bool crossed = (expoSamples[i - 1] < 0.0) != (expoSamples[i] < 0.0);
                if (!crossed) continue;
                if (i < 2000) firstHalfCrossings++; else secondHalfCrossings++;
            }
            SelfTestHost.Check(secondHalfCrossings > firstHalfCrossings * 3,
                "R560: an exponential sweep from 200 to 4000 Hz really climbs in frequency",
                "crossings " + firstHalfCrossings + " then " + secondHalfCrossings);

            var downward = new SweepGenerator(Fs, 100.0, 10.0, 0.1, 1.0, 0.0, SweepMode.Linear);
            double[] down = downward.Generate(100);
            SelfTestHost.Check(down.Length == 100,
                "R560: a sweep may fall as well as rise", "100 Hz to 10 Hz accepted");

            var counter = new SweepGenerator(Fs, 1000.0, 2000.0, 0.1, 1.0, 0.0, SweepMode.Linear);
            counter.Generate(250);
            counter.Generate(250);
            SelfTestHost.Check(counter.SamplesEmitted == 500,
                "R560: SamplesEmitted adds across chunks", "500 after two quarters");

            int before = (int)counter.SamplesEmitted;
            SelfTestHost.Check(counter.Generate(0).Length == 0 && counter.SamplesEmitted == before,
                "R560: asking for zero samples emits nothing and changes no counter",
                "counter stays " + before);

            bool negativeRefused = false;
            try { counter.Generate(-1); }
            catch (ArgumentOutOfRangeException) { negativeRefused = true; }
            SelfTestHost.Check(negativeRefused, "R560: a negative count is refused",
                "-1 -> ArgumentOutOfRangeException");

            var whole = new SweepGenerator(Fs, 1000.0, 2000.0, 0.02, 1.0, 0.0, SweepMode.Linear);
            double[] cycle = whole.Generate(200);
            bool insideCycle = true;
            foreach (double v in cycle) if (Math.Abs(v) > 1.0 + 1e-9) insideCycle = false;
            SelfTestHost.Check(insideCycle,
                "R560: a rising sweep wraps its ramp without a level cliff",
                "200 samples never exceed the amplitude");

            var quiet = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 0.0, 0.0, SweepMode.Linear);
            bool silent = true;
            foreach (double v in quiet.Generate(50)) if (v != 0.0) silent = false;
            SelfTestHost.Check(silent, "R560: an amplitude of zero is silence, not a normalised tone",
                "50 samples, all zero");

            SelfTestHost.Check(quiet.AmplitudeAt(0.05) == 0.0,
                "R560: the glide at zero amplitude reports zero at every time",
                "AmplitudeAt(T/2) 0.000");
        }
    }
}
