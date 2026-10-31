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

        public const int StftSize = 64;
        public const int StftHop = 32;
        public const int StftFrames = 48;

        /// <summary>A chirp-like synthetic waveform with an optional explicit
        /// invalid sample. It never reads a board, file, or acquisition buffer.</summary>
        public static double[] StftFixture(bool includeGap)
        {
            var samples = new double[StftSize + (StftFrames - 1) * StftHop];
            double duration = (samples.Length - 1) / SpectrumSampleRate;
            for (int i = 0; i < samples.Length; i++)
            {
                double time = i / SpectrumSampleRate;
                samples[i] = 0.7 * Math.Sin(2.0 * Math.PI * (3000.0 * time + 4500.0 * time * time / duration));
            }
            if (includeGap) samples[700] = double.NaN;
            return samples;
        }

        /// <summary>Copy one bounded batch STFT result. Time edges are the
        /// product's frame-cell starts. Frequency bands are centred on the
        /// actual bins and clipped to [0, Nyquist]; this intentionally differs
        /// from the product's floor-based CellDb ownership. No interpolation.
        /// The caller must keep the source stable during this copy. When the
        /// source reports amplitude failures without cell identities, every
        /// cell is unknown rather than silently presenting its dB floor.</summary>
        public static NativeHeatmap StftSnapshot(StftResult result)
        {
            if (result == null) throw new ArgumentNullException("result");
            if (result.FftSize < 8 || !FftEngine.IsPowerOfTwo(result.FftSize)
                || result.Hop < 1 || result.Hop > result.FftSize
                || result.FrameCount < 1 || result.FrameCount > NativeHeatmap.MaxColumns
                || result.Bins != result.FftSize / 2 + 1 || result.Bins > NativeHeatmap.MaxRows
                || !NativeTrace.IsFinite(result.SampleRateHz) || result.SampleRateHz <= 0
                || result.BinWidthHz != result.SampleRateHz / result.FftSize
                || result.HopSeconds != (double)result.Hop / result.SampleRateHz
                || result.WindowSeconds != (double)result.FftSize / result.SampleRateHz
                || result.NonFiniteFrames < 0 || result.NonFiniteFrames > result.FrameCount
                || result.InvalidAmplitudeCells < 0 || result.Db == null || result.Db.Length != result.FrameCount
                || result.FrameStartSeconds == null || result.FrameStartSeconds.Length != result.FrameCount)
                throw new ArgumentException("Invalid or unsupported STFT result.", "result");
            var times = new double[result.FrameCount + 1];
            var frequencies = new double[result.Bins + 1];
            var levels = new double[result.Bins, result.FrameCount];
            for (int f = 0; f < result.FrameCount; f++)
            {
                double expected = ((double)f * result.Hop + (result.FftSize - result.Hop) / 2.0) / result.SampleRateHz;
                if (result.FrameStartSeconds[f] != expected || result.Db[f] == null || result.Db[f].Length != result.Bins)
                    throw new ArgumentException("STFT frame coordinates or dimensions do not match metadata.", "result");
                times[f] = result.FrameStartSeconds[f];
                for (int k = 0; k < result.Bins; k++)
                {
                    double value = result.Db[f][k];
                    levels[k, f] = result.InvalidAmplitudeCells != 0 || !NativeTrace.IsFinite(value) ? double.NaN : value;
                }
            }
            times[result.FrameCount] = times[result.FrameCount - 1] + result.HopSeconds;
            frequencies[0] = 0;
            for (int k = 1; k < result.Bins; k++) frequencies[k] = (k - 0.5) * result.BinWidthHz;
            frequencies[result.Bins] = result.SampleRateHz / 2.0;
            return new NativeHeatmap(times, frequencies, levels);
        }

        public static NativeHeatmap CalculatedStftFixture(bool includeGap)
        {
            StftResult result = StftAnalyzer.Analyze(StftFixture(includeGap), SpectrumSampleRate, WindowKind.Hann, StftSize, StftHop);
            return StftSnapshot(result);
        }

        public static NativeTrace CalculatedSpectrumFixture(WindowKind window)
        {
            if (window != WindowKind.Hann && window != WindowKind.Rect)
                throw new ArgumentOutOfRangeException("window");
            return SpectrumSnapshot(SpectrumAnalyzer.Analyze(SpectrumFixture(), SpectrumSampleRate, window, 1));
        }
    }
}
