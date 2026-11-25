using System;
using Enf.OcsFFT.Core.Audio;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Scope-only adapter from independent, end-aligned channel tails
    /// to WAV's equal-length, unitless normalized channels. CSV/JSON/MAT keep
    /// their own full-precision/timebase contracts. This is not a resampler.</summary>
    public static class ScopeWavExport
    {
        /// <summary>The scope Save dialog orders WAV formats float, 16, 24;
        /// WavDepth's enum order is 16, 24, float. Never cast the dialog
        /// index (or an index-derived ordinal) to a depth.</summary>
        public static bool TryDepthForFilter(int filterIndex, out WavDepth depth)
        {
            switch (filterIndex)
            {
                case 4: depth = WavDepth.Float32; return true;
                case 5: depth = WavDepth.Pcm16; return true;
                case 6: depth = WavDepth.Pcm24; return true;
                default: depth = default(WavDepth); return false;
            }
        }

        public static double[][] Prepare(double[][] channels, double rateHz, WavDepth depth)
        {
            if (channels == null || channels.Length == 0)
                throw new ArgumentException("No scope channels to export.", "channels");
            int bytes = depth == WavDepth.Float32 ? 4
                : depth == WavDepth.Pcm24 ? 3 : depth == WavDepth.Pcm16 ? 2 : 0;
            if (bytes == 0) throw new ArgumentOutOfRangeException("depth");
            // The current writer casts the channel count and block align
            // to signed 16-bit fields; reject rather than wrap either one.
            if ((long)channels.Length * bytes > short.MaxValue)
                throw new ArgumentException("WAV channel count/block alignment exceeds this writer's header fields.", "channels");
            // WavFile encodes a 32-bit INTEGER sample rate and byte rate.
            // Truncating a fractional acquisition clock changes time/phase
            // without a warning; wrapping the byte rate can make the header
            // undecodable. WAV cannot carry that exact clock: refuse it.
            if (!(rateHz >= 1) || double.IsInfinity(rateHz)
                || rateHz != Math.Truncate(rateHz)
                || rateHz > int.MaxValue / ((double)channels.Length * bytes))
                throw new ArgumentException("WAV needs a positive whole-number rate with a representable byte rate; use CSV/MAT for this acquisition clock.", "rateHz");
            int count = int.MaxValue;
            foreach (double[] channel in channels)
            {
                if (channel == null || channel.Length == 0)
                    throw new ArgumentException("Every selected scope channel must have samples.", "channels");
                if (channel.Length < count) count = channel.Length;
            }
            long dataBytes = (long)count * channels.Length * bytes;
            if (dataBytes + 36 + (dataBytes & 1) > int.MaxValue)
                throw new ArgumentException("WAV RIFF/data size exceeds this writer's representable buffer; choose CSV/MAT or a shorter window.", "channels");
            double peak = 0;
            for (int ch = 0; ch < channels.Length; ch++)
            {
                int offset = channels[ch].Length - count;
                for (int i = 0; i < count; i++)
                {
                    double v = channels[ch][offset + i];
                    if (double.IsNaN(v) || double.IsInfinity(v))
                        throw new ArgumentException("WAV cannot represent an invalid scope sample or a gap without inventing audio; choose CSV/MAT or a continuous finite window.", "channels");
                    double abs = Math.Abs(v);
                    if (abs > peak) peak = abs;
                }
            }
            var normalized = new double[channels.Length][];
            for (int ch = 0; ch < channels.Length; ch++)
            {
                int offset = channels[ch].Length - count;
                normalized[ch] = new double[count];
                for (int i = 0; i < count; i++)
                    normalized[ch][i] = peak > 0 ? channels[ch][offset + i] / peak : 0;
            }
            return normalized;
        }
    }
}
