// R562: the noise and filter battery — seeds, chunks, windows, refusals.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class NoiseFilterBatteryTests
    {
        private const double Fs = 10000.0;

        private static SignalGenerator White(int seed) { return new SignalGenerator(Fs, null, 0.1, 0.0, seed); }

        private static double Rms(double[] x)
        {
            double e = 0.0;
            for (int i = 0; i < x.Length; i++) e += x[i] * x[i];
            return Math.Sqrt(e / x.Length);
        }

        private static bool Same(double[] x, double[] y)
        {
            if (x.Length != y.Length) return false;
            for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
            return true;
        }

        public static void Run()
        {
            SelfTestHost.Section("Noise and filter battery (R562)");

            double[] a = White(11).Generate(20000);
            SelfTestHost.Check(Same(a, White(11).Generate(20000)),
                "R562: one seed reproduces twenty thousand samples", "bit for bit");
            SelfTestHost.Check(!Same(a, White(12).Generate(20000)),
                "R562: a neighbouring seed is a different stream", "seed 11 vs 12");

            var chunked = White(11);
            double[] p1 = chunked.Generate(7000), p2 = chunked.Generate(13000);
            double[] joined = new double[20000];
            Array.Copy(p1, 0, joined, 0, 7000);
            Array.Copy(p2, 0, joined, 7000, 13000);
            SelfTestHost.Check(Same(joined, a), "R562: chunking does not change the noise",
                "7000 + 13000 equals one 20000 call");

            var again = White(11);
            again.Generate(500);
            again.Reset();
            SelfTestHost.Check(Same(again.Generate(20000), a), "R562: Reset rewinds the stream exactly",
                "after 500 samples the twenty thousand window repeats");

            double rms = Rms(a);
            SelfTestHost.Check(rms > 0.095 && rms < 0.105,
                "R562: the white RMS lands on 0.1 within five percent", "rms " + rms.ToString("F5"));

            var silent = new SignalGenerator(Fs, null, 0.0, 0.0, 3);
            bool allZero = true;
            foreach (double v in silent.Generate(5000)) if (v != 0.0) allZero = false;
            SelfTestHost.Check(allZero, "R562: noise of zero is silence, not a low floor", "5000 zeros");

            var dcOnly = new SignalGenerator(Fs, null, 0.0, 1.25, 3);
            bool flatDc = true;
            foreach (double v in dcOnly.Generate(1000)) if (v != 1.25) flatDc = false;
            SelfTestHost.Check(flatDc, "R562: a DC-only source is exactly the offset", "-every sample 1.250");

            var tone = new SignalGenerator(Fs, new[] { new Tone(1000.0, 1.0, 0.0) }, 0.0, 0.0, 1);
            double[] toneSamples = tone.Generate(10000);
            double toneRms = Rms(toneSamples);
            SelfTestHost.Check(Math.Abs(toneRms - 0.7071067811865476) < 0.004,
                "R562: a unit sine reads RMS 1 over root two", "rms " + toneRms.ToString("F5"));

            double tonePeak = 0.0;
            foreach (double v in toneSamples) if (Math.Abs(v) > tonePeak) tonePeak = Math.Abs(v);
            SelfTestHost.Check(tonePeak > 0.95 && tonePeak <= 1.0 + 1e-9,
                "R562: a 1 kHz tone on a 10 kHz grid samples near, never past, its amplitude",
                "peak " + tonePeak.ToString("F6") + " (sin of the tenth-sample grid, so 0.951)");

            bool negativeRefused = false;
            try { tone.Generate(-5); }
            catch (ArgumentOutOfRangeException) { negativeRefused = true; }
            SelfTestHost.Check(negativeRefused, "R562: a negative count is refused by the generator",
                "-5 -> ArgumentOutOfRangeException");

            var flat = new FilteredSource(White(11), Fs / 2.0);
            SelfTestHost.Check(flat.IsPassthrough && Same(flat.Generate(20000), a),
                "R562: a Nyquist cutoff is an exact passthrough", "output equals input");

            var above = new FilteredSource(White(11), Fs);
            double[] aboveOut = above.Generate(2000);
            bool aboveFinite = aboveOut.Length == 2000;
            foreach (double v in aboveOut) if (double.IsNaN(v) || double.IsInfinity(v)) aboveFinite = false;
            SelfTestHost.Check(above.IsPassthrough && aboveFinite,
                "R562: a cutoff above Nyquist is still a passthrough and stays finite",
                "IsPassthrough true over 2000 samples");

            var norm = new FilteredSource(White(11), 1000.0, true);
            double[] normed = norm.Generate(20000);
            double normRms = Rms(normed);
            SelfTestHost.Check(normRms > 0.09 && normRms < 0.11,
                "R562: the normalised low-pass holds the 0.1 RMS", "rms " + normRms.ToString("F5"));

            var raw = new FilteredSource(White(11), 1000.0);
            double rawRms = Rms(raw.Generate(20000));
            SelfTestHost.Check(rawRms < 0.08 && rawRms > 0.01,
                "R562: the plain low-pass attenuates instead of preserving", "rms " + rawRms.ToString("F5"));

            var norm2 = new FilteredSource(White(11), 1000.0, true);
            SelfTestHost.Check(Same(norm2.Generate(20000), normed),
                "R562: the filtered stream is deterministic for a fixed seed", "bit for bit");

            var normReset = new FilteredSource(White(11), 1000.0, true);
            normReset.Generate(300);
            normReset.Reset();
            SelfTestHost.Check(Same(normReset.Generate(20000), normed),
                "R562: the filter Reset rewinds the inner source and the state", "window repeats");

            bool nanCutoff = false, zeroCutoff = false, negativeCutoff = false, nullInner = false;
            try { new FilteredSource(White(1), double.NaN); } catch (ArgumentOutOfRangeException) { nanCutoff = true; }
            try { new FilteredSource(White(1), 0.0); } catch (ArgumentOutOfRangeException) { zeroCutoff = true; }
            try { new FilteredSource(White(1), -1.0); } catch (ArgumentOutOfRangeException) { negativeCutoff = true; }
            try { new FilteredSource(null, 100.0); } catch (ArgumentNullException) { nullInner = true; }
            SelfTestHost.Check(nanCutoff && zeroCutoff && negativeCutoff && nullInner,
                "R562: NaN, zero and negative cutoffs and a missing source are all refused",
                "four for four");

            var nearDc = new FilteredSource(White(21), 1e-6);
            double[] nearDcSamples = nearDc.Generate(4000);
            double nearDcPeak = 0.0;
            bool nearDcFinite = true;
            foreach (double v in nearDcSamples)
            {
                if (double.IsNaN(v) || double.IsInfinity(v)) nearDcFinite = false;
                if (Math.Abs(v) > nearDcPeak) nearDcPeak = Math.Abs(v);
            }
            SelfTestHost.Check(nearDcFinite && nearDcPeak < 0.2,
                "R562: a cutoff near DC stays finite and quiet",
                "peak " + nearDcPeak.ToString("F6"));

            var wide = new FilteredSource(White(31), 4000.0);
            double wideRms = Rms(wide.Generate(20000));
            SelfTestHost.Check(wideRms > rawRms,
                "R562: a wider cutoff passes more noise than a narrow one",
                "4000 Hz " + wideRms.ToString("F5") + " beats 1000 Hz " + rawRms.ToString("F5"));

            SelfTestHost.Check(new FilteredSource(White(41), 500.0).Generate(123).Length == 123,
                "R562: the filter emits exactly the number of samples it is asked for",
                "123 in, 123 out");

            SelfTestHost.Check(new FilteredSource(White(41), 500.0).SampleRateHz == Fs,
                "R562: the filter reports its inner source rate", "10000 Hz");
        }
    }
}
