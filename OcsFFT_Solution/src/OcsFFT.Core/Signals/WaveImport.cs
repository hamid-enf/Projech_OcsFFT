// =====================================================================
// ENF OcsFFT — Core / Signals / WaveImport.cs
// ---------------------------------------------------------------------------
// Stage 3.7: bring REAL external data into the arbitrary-waveform editor.
//
// WAV (RIFF): strict little-endian parser — PCM (8/16/24-bit) and IEEE
// float (32/64-bit), mono or multichannel (the FIRST channel is taken and
// the channel count is reported honestly). Every chunk size is validated
// against the actual byte count; word-alignment padding honoured.
// PCM samples are normalized to [-1, +1] by the full scale of the type:
//   8-bit unsigned (b-128)/128 · 16-bit /32768 · 24-bit /8388608 ·
//   32-bit int /2147483648 · floats pass through.
//
// CSV: culture-invariant, one value per line OR "index, value" pairs
// (0-based, contiguous); '#'-comments and blank lines skipped; a single
// non-numeric header line at the top is skipped. The DECIMAL POINT is the
// only decimal separator (a comma is a column separator — so "0,5" is the
// pair index 0, value 5, never 0.5).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>A parsed WAV file: first-channel samples in [-1, +1] (floats as-is).</summary>
    public sealed class WaveFile
    {
        public double[] Samples;
        public double SampleRateHz;
        public int Channels;
        public int BitsPerSample;
        public bool IsFloat;
    }

    /// <summary>WAV + CSV import for the arbitrary-waveform editor.</summary>
    public static class WaveImport
    {
        // ------------------------------------------------------------------
        // WAV
        // ------------------------------------------------------------------
        /// <summary>Parse a WAV (RIFF) byte array — the FIRST channel (the
        /// v1 law; see FromWavMulti for the stereo split). Strict: every
        /// rule violation throws.</summary>
        /// <exception cref="ArgumentException">Plain-language message on any malformed input.</exception>
        public static WaveFile FromWav(byte[] bytes)
        {
            double[][] channels;
            double rate;
            int bits;
            bool isFloat;
            FromWavMulti(bytes, out channels, out rate, out bits, out isFloat);
            return new WaveFile
            {
                Samples = channels[0],
                SampleRateHz = rate,
                Channels = channels.Length,
                BitsPerSample = bits,
                IsFloat = isFloat
            };
        }

        /// <summary>R224 (the editor completion): parse a WAV with EVERY
        /// channel — the stereo split (L -> channel A, R -> channel B).
        /// Same strict parser, same normalisation, one array per
        /// channel.</summary>
        public static void FromWavMulti(byte[] bytes, out double[][] channels,
            out double sampleRateHz, out int bitsPerSample, out bool isFloat)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length < 12
                || bytes[0] != (byte)'R' || bytes[1] != (byte)'I' || bytes[2] != (byte)'F' || bytes[3] != (byte)'F')
            {
                throw new ArgumentException("Not a WAV file (missing the RIFF header).");
            }
            if (bytes[8] != (byte)'W' || bytes[9] != (byte)'A' || bytes[10] != (byte)'V' || bytes[11] != (byte)'E')
            {
                throw new ArgumentException("Not a WAV file (missing the WAVE tag).");
            }

            channels = null;
            sampleRateHz = 0;
            bitsPerSample = -1;
            isFloat = false;
            int fmtFormat = -1, fmtChannels = -1, fmtBits = -1, fmtAlign = -1;
            double fmtRate = 0;
            int dataOffset = -1, dataSize = -1;

            int pos = 12;
            while (pos + 8 <= bytes.Length)
            {
                string id = new string(new[] { (char)bytes[pos], (char)bytes[pos + 1], (char)bytes[pos + 2], (char)bytes[pos + 3] });
                int size = ReadInt32(bytes, pos + 4);
                pos += 8;
                if (size < 0 || pos + size > bytes.Length)
                {
                    throw new ArgumentException("Truncated chunk '" + id + "' (declares " + size
                        + " bytes, only " + (bytes.Length - pos) + " remain).");
                }

                if (id == "fmt " && size >= 16)
                {
                    fmtFormat = ReadInt16(bytes, pos);
                    fmtChannels = ReadInt16(bytes, pos + 2);
                    fmtRate = ReadInt32(bytes, pos + 4);
                    fmtAlign = ReadInt16(bytes, pos + 12);
                    fmtBits = ReadInt16(bytes, pos + 14);
                    if ((ushort)fmtFormat == 0xFFFE && size >= 40)
                    {
                        int subFmt = ReadInt16(bytes, pos + 24);
                        if (subFmt == 1 || subFmt == 3) fmtFormat = subFmt;
                    }
                }
                else if (id == "data")
                {
                    dataOffset = pos;
                    dataSize = size;
                }

                pos += size + (size & 1);   // chunks are word-aligned (pad byte)
            }

            if (fmtFormat < 0)
            {
                throw new ArgumentException("WAV file has no 'fmt ' chunk.");
            }
            if (dataOffset < 0)
            {
                throw new ArgumentException("WAV file has no 'data' chunk.");
            }

            // (isFloat is the OUT parameter — the pre-multi rebuild declared
            // a local here, which C# scope rules turned into CS0841/CS0136.)
            if (fmtFormat == 1)
            {
                isFloat = false;
                if (fmtBits != 8 && fmtBits != 16 && fmtBits != 24 && fmtBits != 32)
                {
                    throw new ArgumentException("Unsupported PCM sample size: " + fmtBits
                        + " bits (supported: 8, 16, 24, 32).");
                }
            }
            else if (fmtFormat == 3)
            {
                isFloat = true;
                if (fmtBits != 32 && fmtBits != 64)
                {
                    throw new ArgumentException("Unsupported IEEE-float sample size: " + fmtBits
                        + " bits (supported: 32, 64).");
                }
            }
            else
            {
                throw new ArgumentException("Unsupported WAV audio format " + fmtFormat
                    + " (only PCM = 1 and IEEE float = 3 are supported).");
            }

            if (fmtChannels < 1) throw new ArgumentException("WAV channel count must be at least 1.");
            if (fmtRate <= 0) throw new ArgumentException("WAV sample rate must be positive.");
            int frameSize = fmtChannels * (fmtBits / 8);
            if (fmtAlign != frameSize)
            {
                throw new ArgumentException("WAV block align " + fmtAlign + " does not match channels x sample size ("
                    + frameSize + ").");
            }
            if (dataSize % frameSize != 0)
            {
                throw new ArgumentException("WAV data size " + dataSize + " is not a multiple of the frame size "
                    + frameSize + ".");
            }

            int frames = dataSize / frameSize;
            if (frames <= 0) throw new System.IO.InvalidDataException("WAV file contains no audio frames.");
            int bytesPerSample = fmtBits / 8;
            channels = new double[fmtChannels][];
            for (int c = 0; c < fmtChannels; c++) channels[c] = new double[frames];
            for (int f = 0; f < frames; f++)
            {
                int frameOffset = dataOffset + f * frameSize;
                for (int c = 0; c < fmtChannels; c++)
                {
                    int o = frameOffset + c * bytesPerSample;
                    if (!isFloat)
                    {
                        switch (fmtBits)
                        {
                            case 8:
                                channels[c][f] = (bytes[o] - 128) / 128.0;
                                break;
                            case 16:
                                channels[c][f] = ReadInt16(bytes, o) / 32768.0;
                                break;
                            case 24:
                                {
                                    int v = bytes[o] | (bytes[o + 1] << 8) | (bytes[o + 2] << 16);
                                    if ((v & 0x800000) != 0) v -= 0x1000000;   // sign-extend
                                    channels[c][f] = v / 8388608.0;
                                    break;
                                }
                            default:
                                channels[c][f] = ReadInt32(bytes, o) / 2147483648.0;
                                break;
                        }
                    }
                    else if (fmtBits == 32)
                    {
                        channels[c][f] = BitConverter.ToSingle(bytes, o);
                    }
                    else
                    {
                        channels[c][f] = BitConverter.ToDouble(bytes, o);
                    }
                }
            }
            sampleRateHz = fmtRate;
            bitsPerSample = fmtBits;
        }

        private static int ReadInt16(byte[] b, int offset)
        {
            return (short)(b[offset] | (b[offset + 1] << 8));
        }

        private static int ReadInt32(byte[] b, int offset)
        {
            return (int)((uint)b[offset] | ((uint)b[offset + 1] << 8)
                | ((uint)b[offset + 2] << 16) | ((uint)b[offset + 3] << 24));
        }

        // ------------------------------------------------------------------
        // CSV
        // ------------------------------------------------------------------
        /// <summary>
        /// Parse a sample table from CSV text: one value per line, or
        /// "index, value" pairs (0-based and contiguous). Culture-invariant;
        /// '#' comments and blank lines skipped; one leading header line
        /// (first cell non-numeric) is tolerated.
        /// </summary>
        /// <exception cref="ArgumentException">Line number + content on any malformed line.</exception>
        public static double[] FromCsv(string text)
        {
            if (text == null) throw new ArgumentNullException("text");
            var values = new List<double>();
            bool sawHeader = false;
            bool twoColumns = false;
            int expectedIndex = 0;

            // R719 (F-21): a classic-Mac file is CR-only. The old replace
            // handled \r\n and left a lone \r embedded, so the whole file
            // arrived as ONE "line" and the refusal quoted all of it. Every
            // other branch here is careful about separators and culture; the
            // line-ending assumption was the last gap.
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;

                string[] cols = line.Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);

                // Tolerate exactly one header line at the top (first cell not a
                // NUMBER — a fractional value like 0.5 is DATA, never a header;
                // R35 fix: this used to test IsInteger and ate the first
                // fractional sample of a header-less file).
                if (cols.Length > 0 && values.Count == 0 && !sawHeader
                    && !IsNumber(cols[0]))
                {
                    sawHeader = true;
                    continue;
                }

                if (cols.Length == 1)
                {
                    if (twoColumns)
                    {
                        throw new ArgumentException("Line " + (i + 1) + ": expected 'index, value', got \""
                            + line + "\".");
                    }
                    double value;
                    if (!double.TryParse(cols[0], NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                    {
                        throw new ArgumentException("Line " + (i + 1) + ": invalid number \"" + cols[0] + "\".");
                    }
                    // R719 (F-20): TryParse("1e999") returns TRUE with +Inf on
                    // .NET Framework. The table then carried a value that was
                    // never in the file ("no invented data" broken by the
                    // reader itself). ExpressionEvaluator.Sample already takes
                    // the opposite, correct position for the same literal.
                    if (double.IsNaN(value) || double.IsInfinity(value))
                    {
                        throw new ArgumentException("Line " + (i + 1) + ": value \"" + cols[0]
                            + "\" is not a finite number.");
                    }
                    values.Add(value);
                }
                else if (cols.Length == 2)
                {
                    if (values.Count == 0 && !twoColumns) twoColumns = true;
                    if (!twoColumns)
                    {
                        throw new ArgumentException("Line " + (i + 1) + ": expected one value per line, got \""
                            + line + "\".");
                    }
                    int index;
                    if (!int.TryParse(cols[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out index))
                    {
                        throw new ArgumentException("Line " + (i + 1) + ": index must be an integer, got \""
                            + cols[0] + "\".");
                    }
                    if (index != expectedIndex)
                    {
                        throw new ArgumentException("Line " + (i + 1) + ": index " + index
                            + " breaks the 0-based contiguous sequence (expected " + expectedIndex + ").");
                    }
                    double value;
                    if (!double.TryParse(cols[1], NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                    {
                        throw new ArgumentException("Line " + (i + 1) + ": invalid number \"" + cols[1] + "\".");
                    }
                    // R719 (F-20): see the single-column note above.
                    if (double.IsNaN(value) || double.IsInfinity(value))
                    {
                        throw new ArgumentException("Line " + (i + 1) + ": value \"" + cols[1]
                            + "\" is not a finite number.");
                    }
                    values.Add(value);
                    expectedIndex++;
                }
                else
                {
                    throw new ArgumentException("Line " + (i + 1) + ": expected 1 or 2 columns, got "
                        + cols.Length + " (\"" + line + "\").");
                }
            }
            return values.ToArray();
        }

        private static bool IsNumber(string text)
        {
            // R719 (F-20): "1e999" parses TRUE with +Inf, so a line of it was
            // accepted as DATA. A header test must not call an overflowing
            // literal numeric.
            double dummy;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out dummy)
                && !double.IsNaN(dummy) && !double.IsInfinity(dummy);
        }

        /// <summary>Format a table as one value per line (invariant "R").</summary>
        public static string ToCsv(double[] values)
        {
            if (values == null) return "";
            var sb = new StringBuilder(values.Length * 12);
            for (int i = 0; i < values.Length; i++)
            {
                sb.Append(values[i].ToString("R", CultureInfo.InvariantCulture)).Append("\r\n");
            }
            return sb.ToString();
        }
    }
}
