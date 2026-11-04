// R573 (SL-18, the coherence half): spectral lines that loop, and the refusals
// that keep a non-coherent table from pretending it does not jump.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class SpectrumSynthesizerCoherenceTests
    {
        private const double Fs = 10000.0;
        private const int N = 1000;

        private static double Rms(double[] x)
        {
            double e = 0.0;
            for (int i = 0; i < x.Length; i++) e += x[i] * x[i];
            return Math.Sqrt(e / x.Length);
        }

        private static bool Refused(Action action)
        {
            try { action(); }
            catch (ArgumentOutOfRangeException) { return true; }
            return false;
        }

        public static void Run()
        {
            SelfTest.Section("Spectral line coherence (R573/SL-18)");

            double[] coherent = SpectrumSynthesizer.Synthesize(Fs, N,
                new List<double> { 1000.0 }, new List<double> { 1.0 }, new List<double> { 0.0 });
            SelfTest.Check(LoopSeam.IsSeamless(coherent),
                "R573: a line that lands on whole cycles loops without a seam",
                "100 cycles in 1000 samples, rho " + LoopSeam.SeamRatio(coherent).ToString("F4"));

            double[] offGrid = SpectrumSynthesizer.Synthesize(Fs, N,
                new List<double> { 1234.0 }, new List<double> { 1.0 }, new List<double> { 0.0 });
            SelfTest.Check(!LoopSeam.IsSeamless(offGrid),
                "R573: an off-grid line jumps at the loop seam and the law says so",
                "1234 Hz is not whole cycles in 1000 samples");

            SelfTest.Check(Math.Abs(Rms(coherent) - 0.7071067811865476) < 0.002,
                "R573: a unit spectral line reads the root-two RMS", "rms " + Rms(coherent).ToString("F5"));

            double peak = 0.0;
            foreach (double v in coherent) if (Math.Abs(v) > peak) peak = Math.Abs(v);
            SelfTest.Check(peak > 0.999 && peak <= 1.0000001,
                "R573: a whole-cycle unit line touches its amplitude exactly",
                "peak " + peak.ToString("F6"));

            double[] phased = SpectrumSynthesizer.Synthesize(Fs, N,
                new List<double> { 1000.0 }, new List<double> { 1.0 }, new List<double> { 90.0 });
            double[] magnitudes = new double[phased.Length];
            double[] baseMagnitudes = new double[coherent.Length];
            for (int i = 0; i < phased.Length; i++)
            {
                magnitudes[i] = Math.Abs(phased[i]);
                baseMagnitudes[i] = Math.Abs(coherent[i]);
            }
            Array.Sort(magnitudes);
            Array.Sort(baseMagnitudes);
            bool sameMagnitudes = true;
            for (int i = 0; i < magnitudes.Length; i++)
                if (Math.Abs(magnitudes[i] - baseMagnitudes[i]) > 1e-9) sameMagnitudes = false;
            SelfTest.Check(sameMagnitudes && Math.Abs(Rms(phased) - Rms(coherent)) < 1e-9,
                "R573: a ninety degree phase rotates the table without moving its amplitude",
                "sorted magnitudes and RMS are identical to the zero-phase table");

            double[] two = SpectrumSynthesizer.Synthesize(Fs, N,
                new List<double> { 1000.0, 2000.0 }, new List<double> { 1.0, 1.0 }, new List<double> { 0.0, 0.0 });
            double twoWant = Math.Sqrt(0.5 + 0.5);
            SelfTest.Check(Math.Abs(Rms(two) - twoWant) < 0.005,
                "R573: two independent unit lines add in power, not in amplitude",
                "rms " + Rms(two).ToString("F5") + " against " + twoWant.ToString("F5"));

            double twoPeak = 0.0;
            foreach (double v in two) if (Math.Abs(v) > twoPeak) twoPeak = Math.Abs(v);
            SelfTest.Check(twoPeak <= 2.0 + 1e-9,
                "R573: the sum of two lines never leaves the sum of their amplitudes",
                "peak " + twoPeak.ToString("F4") + " bounded by 2.000");

            double[] empty = SpectrumSynthesizer.Synthesize(Fs, 64,
                new List<double>(), new List<double>(), new List<double>());
            bool silent = empty.Length == 64;
            foreach (double v in empty) if (v != 0.0) silent = false;
            SelfTest.Check(silent, "R573: no lines means silence of the requested length",
                "64 zeros");

            bool mismatched = false;
            try
            {
                SpectrumSynthesizer.Synthesize(Fs, 64, new List<double> { 1000.0, 2000.0 },
                    new List<double> { 1.0 }, new List<double> { 0.0, 0.0 });
            }
            catch (ArgumentException) { mismatched = true; }
            SelfTest.Check(mismatched, "R573: three tables of different lengths are refused",
                "2 / 1 / 2 -> ArgumentException");

            bool nullRefused = false;
            try { SpectrumSynthesizer.Synthesize(Fs, 64, null, new List<double>(), new List<double>()); }
            catch (ArgumentNullException) { nullRefused = true; }
            SelfTest.Check(nullRefused, "R573: a missing table is refused", "null -> ArgumentNullException");

            SelfTest.Check(Refused(() => SpectrumSynthesizer.Synthesize(Fs, 64,
                    new List<double> { 5000.0 }, new List<double> { 1.0 }, new List<double> { 0.0 })),
                "R573: a line on Nyquist is refused", "5000 Hz at fs 10000");
            SelfTest.Check(Refused(() => SpectrumSynthesizer.Synthesize(Fs, 64,
                    new List<double> { 0.0 }, new List<double> { 1.0 }, new List<double> { 0.0 })),
                "R573: a zero frequency line is refused", "0 Hz");
            SelfTest.Check(Refused(() => SpectrumSynthesizer.Synthesize(Fs, 64,
                    new List<double> { 1000.0 }, new List<double> { -1.0 }, new List<double> { 0.0 })),
                "R573: a negative amplitude is refused", "-1.0");
            SelfTest.Check(Refused(() => SpectrumSynthesizer.Synthesize(Fs, 64,
                    new List<double> { 1000.0 }, new List<double> { 1.0 }, new List<double> { double.NaN })),
                "R573: a NaN phase is refused", "NaN degrees");
            SelfTest.Check(Refused(() => SpectrumSynthesizer.Synthesize(Fs, 0,
                    new List<double> { 1000.0 }, new List<double> { 1.0 }, new List<double> { 0.0 })),
                "R573: a zero-length table is refused", "length 0");
        }
    }
}
