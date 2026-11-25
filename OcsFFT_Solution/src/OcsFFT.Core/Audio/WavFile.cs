// =====================================================================
// ENF OcsFFT — Core / Audio / WavFile.cs
// ---------------------------------------------------------------------
// R193 (batch 3 of the scan harvest, gap A7): THE WAV CONTAINER. The
// scan's finding: REW exports signals and impulse responses as WAV,
// PulseView exports decoded I2S as WAV — the audio-range interchange
// format every tool speaks. We exported CSV/JSON/MAT/VCD/HTML/enfcap;
// this adds the RIFF/WAVE half (write + read, 16/24-bit PCM and
// 32-bit IEEE float, mono..N channels interleaved).
//
// THE CONTRACT (the twin of mirror_r193.py's W pins):
//   * the canonical 44-byte header for the int depths (fmt chunk 16
//     bytes: PCM=1, IEEE float=3; no cbSize — the reader accepts the
//     extended chunk too, skipping its size);
//   * samples live in [-1, +1]: the int depths CLAMP honestly at
//     full scale (never wrap — +1.5 reads back as 32767/32768, not a
//     negative wrap), the float depth carries every double's float32
//     neighbour verbatim;
//   * the reader walks the chunk list (word-aligned), takes the FIRST
//     fmt and the FIRST data chunk, and refuses everything it does
//     not understand — loudly, never silently.
//
// Refusals (ArgumentException, the messages exact — mirror_r193 W4):
//   "The wave path must not be blank."
//   "The wave needs at least one channel."
//   "Every channel must carry the same non-empty sample count."
//   "The sample rate must be positive."
//   "The wave depth must be one of the supported 16/24/32-float
//   depths."
//   "Not a RIFF file - the first four bytes are not 'RIFF'."
//   "Not a WAVE file - the RIFF type is not 'WAVE'."
//   "The 'fmt ' chunk is missing."
//   "The 'data' chunk is missing."
//   "The wave's format code N is not PCM (1) or IEEE float (3)."
//   "The wave's sample rate must be positive."
//   "The wave's bit depth N is not one of the supported 16/24/32-float
//   depths."
// =====================================================================

using System;
using System.Globalization;
using System.IO;

namespace Enf.OcsFFT.Core.Audio
{
    /// <summary>The WAV sample depth.</summary>
    public enum WavDepth
    {
        /// <summary>16-bit PCM (audio's lingua franca).</summary>
        Pcm16,
        /// <summary>24-bit PCM (the studio depth).</summary>
        Pcm24,
        /// <summary>32-bit IEEE float (no clipping, no quantization —
        /// the round-trip depth).</summary>
        Float32
    }

    /// <summary>One parsed WAV file.</summary>
    public sealed class WavData
    {
        /// <summary>The channels, de-interleaved, in [-1, +1].</summary>
        public double[][] Channels;
        public double SampleRateHz;
        /// <summary>1 = PCM, 3 = IEEE float.</summary>
        public int FormatCode;
        public int BitsPerSample;
        public int ChannelCount { get { return Channels.Length; } }
        public int SampleCount
        {
            get { return Channels.Length > 0 ? Channels[0].Length : 0; }
        }
    }

    /// <summary>The RIFF/WAVE writer + reader.</summary>
    public static class WavFile
    {
        /// <summary>Write channels (in [-1, +1], interleaved) as a WAV
        /// file. The int depths clamp at full scale; Float32 carries
        /// every value's float32 neighbour verbatim.</summary>
        public static void Write(string path, double[][] channels,
            double sampleRateHz, WavDepth depth)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException(
                    "The wave path must not be blank.");
            }
            if (channels == null || channels.Length == 0)
            {
                throw new ArgumentException(
                    "The wave needs at least one channel.");
            }
            int count = channels[0].Length;
            for (int c = 0; c < channels.Length; c++)
            {
                if (channels[c] == null || channels[c].Length == 0
                    || channels[c].Length != count)
                {
                    throw new ArgumentException("Every channel must carry "
                        + "the same non-empty sample count.");
                }
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException(
                    "The sample rate must be positive.");
            }
            int formatCode, bits;
            if (depth == WavDepth.Pcm16)
            {
                formatCode = 1;
                bits = 16;
            }
            else if (depth == WavDepth.Pcm24)
            {
                formatCode = 1;
                bits = 24;
            }
            else if (depth == WavDepth.Float32)
            {
                formatCode = 3;
                bits = 32;
            }
            else
            {
                throw new ArgumentException("The wave depth must be one "
                    + "of the supported 16/24/32-float depths.");
            }
            int bytesPerSample = bits / 8;
            int blockAlign = channels.Length * bytesPerSample;
            long dataBytes = (long)count * blockAlign;
            // RIFF chunks are word-aligned. The pad is part of RIFF's
            // container size, but never part of the data chunk's size.
            long riffSize = 36 + dataBytes + (dataBytes & 1);
            var stream = new MemoryStream();
            WriteAscii(stream, "RIFF");
            WriteInt32(stream, (int)riffSize);
            WriteAscii(stream, "WAVE");
            WriteAscii(stream, "fmt ");
            WriteInt32(stream, 16);
            WriteInt16(stream, (short)formatCode);
            WriteInt16(stream, (short)channels.Length);
            WriteInt32(stream, (int)sampleRateHz);
            WriteInt32(stream, (int)sampleRateHz * blockAlign);
            WriteInt16(stream, (short)blockAlign);
            WriteInt16(stream, (short)bits);
            WriteAscii(stream, "data");
            WriteInt32(stream, (int)dataBytes);
            for (int n = 0; n < count; n++)
            {
                for (int c = 0; c < channels.Length; c++)
                {
                    double v = channels[c][n];
                    if (depth == WavDepth.Float32)
                    {
                        byte[] four = BitConverter.GetBytes((float)v);
                        stream.Write(four, 0, 4);
                    }
                    else if (depth == WavDepth.Pcm16)
                    {
                        long scaled = (long)Math.Round(v * 32768.0);
                        if (scaled > 32767) scaled = 32767;
                        if (scaled < -32768) scaled = -32768;
                        WriteInt16(stream, (short)scaled);
                    }
                    else
                    {
                        long scaled = (long)Math.Round(v * 8388608.0);
                        if (scaled > 8388607) scaled = 8388607;
                        if (scaled < -8388608) scaled = -8388608;
                        // little-endian 3 of the 4 bytes
                        byte[] four = BitConverter.GetBytes((int)scaled);
                        stream.Write(four, 0, 3);
                    }
                }
            }
            if ((dataBytes & 1) != 0) stream.WriteByte(0);
            File.WriteAllBytes(path, stream.ToArray());
        }

        /// <summary>Parse a WAV file. Refuses everything it does not
        /// understand — loudly.</summary>
        public static WavData Read(string path)
        {
            byte[] blob = File.ReadAllBytes(path);
            if (blob.Length < 12 || blob[0] != (byte)'R'
                || blob[1] != (byte)'I' || blob[2] != (byte)'F'
                || blob[3] != (byte)'F')
            {
                throw new ArgumentException("Not a RIFF file - the first "
                    + "four bytes are not 'RIFF'.");
            }
            if (blob[8] != (byte)'W' || blob[9] != (byte)'A'
                || blob[10] != (byte)'V' || blob[11] != (byte)'E')
            {
                throw new ArgumentException("Not a WAVE file - the RIFF "
                    + "type is not 'WAVE'.");
            }
            byte[] fmt = null;
            byte[] data = null;
            int pos = 12;
            while (pos + 8 <= blob.Length)
            {
                var chunkId = System.Text.Encoding.ASCII.GetString(
                    blob, pos, 4);
                int size = ReadInt32(blob, pos + 4);
                int body = pos + 8;
                if (body + size > blob.Length)
                {
                    size = blob.Length - body;   // a truncated tail chunk
                }
                if (chunkId == "fmt " && fmt == null)
                {
                    fmt = new byte[size];
                    Array.Copy(blob, body, fmt, 0, size);
                }
                else if (chunkId == "data" && data == null)
                {
                    data = new byte[size];
                    Array.Copy(blob, body, data, 0, size);
                }
                pos = body + size + (size % 2);  // chunks are word-aligned
            }
            if (fmt == null || fmt.Length < 16)
            {
                throw new ArgumentException("The 'fmt ' chunk is "
                    + "missing.");
            }
            if (data == null)
            {
                throw new ArgumentException("The 'data' chunk is "
                    + "missing.");
            }
            int formatCode = ReadInt16From(fmt, 0);
            int channelCount = ReadInt16From(fmt, 2);
            int rate = ReadInt32From(fmt, 4);
            int bits = ReadInt16From(fmt, 14);
            if (formatCode != 1 && formatCode != 3)
            {
                throw new ArgumentException("The wave's format code "
                    + formatCode.ToString(CultureInfo.InvariantCulture)
                    + " is not PCM (1) or IEEE float (3).");
            }
            if (!(rate > 0))
            {
                throw new ArgumentException("The wave's sample rate must "
                    + "be positive.");
            }
            int bytesPerSample;
            Func<byte[], int, double> decode;
            if (bits == 16 && formatCode == 1)
            {
                bytesPerSample = 2;
                decode = delegate(byte[] d, int o)
                {
                    return ReadInt16From(d, o) / 32768.0;
                };
            }
            else if (bits == 24 && formatCode == 1)
            {
                bytesPerSample = 3;
                decode = delegate(byte[] d, int o)
                {
                    int v = d[o] | (d[o + 1] << 8) | (d[o + 2] << 16);
                    if ((v & 0x800000) != 0)
                    {
                        v |= unchecked((int)0xFF000000);
                    }
                    return v / 8388608.0;
                };
            }
            else if (bits == 32 && formatCode == 3)
            {
                bytesPerSample = 4;
                decode = delegate(byte[] d, int o)
                {
                    return BitConverter.ToSingle(d, o);
                };
            }
            else
            {
                throw new ArgumentException("The wave's bit depth "
                    + bits.ToString(CultureInfo.InvariantCulture)
                    + " is not one of the supported 16/24/32-float "
                    + "depths.");
            }
            if (channelCount < 1)
            {
                throw new ArgumentException("The wave's channel count "
                    + "must be positive.");
            }
            int frames = data.Length / (bytesPerSample * channelCount);
            var channels = new double[channelCount][];
            for (int c = 0; c < channelCount; c++)
            {
                channels[c] = new double[frames];
            }
            for (int f = 0; f < frames; f++)
            {
                for (int c = 0; c < channelCount; c++)
                {
                    int offset = (f * channelCount + c) * bytesPerSample;
                    channels[c][f] = decode(data, offset);
                }
            }
            return new WavData
            {
                Channels = channels,
                SampleRateHz = rate,
                FormatCode = formatCode,
                BitsPerSample = bits
            };
        }

        private static void WriteAscii(MemoryStream stream, string text)
        {
            byte[] bytes = System.Text.Encoding.ASCII.GetBytes(text);
            stream.Write(bytes, 0, bytes.Length);
        }

        private static void WriteInt32(MemoryStream stream, int value)
        {
            byte[] bytes = BitConverter.GetBytes(value);
            stream.Write(bytes, 0, 4);
        }

        private static void WriteInt16(MemoryStream stream, short value)
        {
            byte[] bytes = BitConverter.GetBytes(value);
            stream.Write(bytes, 0, 2);
        }

        private static int ReadInt32(byte[] blob, int offset)
        {
            return blob[offset] | (blob[offset + 1] << 8)
                | (blob[offset + 2] << 16) | (blob[offset + 3] << 24);
        }

        private static int ReadInt32From(byte[] chunk, int offset)
        {
            return ReadInt32(chunk, offset);
        }

        private static int ReadInt16From(byte[] chunk, int offset)
        {
            return (short)(chunk[offset] | (chunk[offset + 1] << 8));
        }
    }
}
