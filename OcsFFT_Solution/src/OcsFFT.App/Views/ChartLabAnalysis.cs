// Chart Lab adapters: product calculations on bounded synthetic fixtures only.
// The independent renderer has no Core or SciChart dependency.
using System;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.App.Views
{
    public static class ChartLabAnalysis
    {
        public const int SpectrumSize = 1024;
        public const double SpectrumSampleRate = 48000.0;

        /// <summary>Generated waveform, not input from an instrument.</summary>
        public static double[] SpectrumFixture()
        {
            var samples = new double[SpectrumSize];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = 0.7 * Math.Sin(2.0 * Math.PI * 32 * i / SpectrumSize)
                    + 0.25 * Math.Sin(2.0 * Math.PI * 123 * i / SpectrumSize);
            return samples;
        }

        /// <summary>Copy actual analyzer bins into the display snapshot.
        /// The caller must not mutate the result while it is being copied.
        /// A poisoned input invalidates the WHOLE spectrum: the analyzer's
        /// dB floor must not make a broken input look like silence.</summary>
        public static NativeTrace SpectrumSnapshot(SpectrumResult result)
        {
            if (result == null) throw new ArgumentNullException("result");
            if (result.Length < 2 || !FftEngine.IsPowerOfTwo(result.Length)
                || result.NonFiniteSamples < 0 || result.NonFiniteSamples > result.Length
                || !NativeTrace.IsFinite(result.SampleRateHz) || result.SampleRateHz <= 0
                || result.BinWidthHz != result.SampleRateHz / result.Length
                || result.Frequencies == null || result.Db == null
                || result.Frequencies.Length != result.Length / 2 + 1
                || result.Db.Length != result.Frequencies.Length
                || result.Db.Length > NativeTrace.MaxSamples)
                throw new ArgumentException("Invalid or unsupported spectrum result.", "result");
            var hz = (double[])result.Frequencies.Clone();
            var db = new double[result.Db.Length];
            for (int k = 0; k < db.Length; k++)
            {
                if (hz[k] != k * result.BinWidthHz)
                    throw new ArgumentException("Spectrum frequency bins do not match its metadata.", "result");
                double value = result.Db[k];
                db[k] = result.NonFiniteSamples != 0 || !NativeTrace.IsFinite(value) ? double.NaN : value;
            }
            return new NativeTrace(hz, db, null, NativeTraceMode.Analog);
        }

        public static NativeTrace CalculatedSpectrumFixture(WindowKind window)
        {
            if (window != WindowKind.Hann && window != WindowKind.Rect)
                throw new ArgumentOutOfRangeException("window");
            return SpectrumSnapshot(SpectrumAnalyzer.Analyze(SpectrumFixture(), SpectrumSampleRate, window, 1));
        }
    }
}
