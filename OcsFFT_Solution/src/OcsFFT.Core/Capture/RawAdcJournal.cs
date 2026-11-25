// Exact ADC-code journal, one channel per file. This is a storage primitive,
// NOT an end-to-end lossless verdict. It deliberately does not subscribe to
// DeviceDataEventArgs: those values have already been calibrated to double.
// The acquisition integration must hand it the original signed codes before
// engineering-unit conversion, off the UDP receive thread.
using System;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.Core.Capture
{
    public sealed class RawAdcBlock
    {
        public long FirstIndex;
        public bool IndexEstimated;
        public short[] Codes;
    }

    public sealed class RawAdcInspection
    {
        public int ResolutionBits;
        public int CodeBits;
        public double SampleRateHz;
        public string Channel;
        public long Samples;
        public long Blocks;
        public long IndexGaps;
        public bool IndexEstimated;
        public long FirstIndex = -1; // -1 means the file contains no ADC codes
        // Sealed means the FILE ended cleanly. It does not certify that the
        // board sent every sample, the UDP link delivered it, or the Scope
        // consumed the acquisition tail.
        public bool Sealed;
    }

    /// <summary>
    /// Versioned, CRC-protected binary archive of signed ADC codes. No
    /// calibration, min/max, decimation, floating-point conversion or chart
    /// work occurs here. On-wire I8 is a signed 8-bit code, NOT an I16 code
    /// multiplied by 256; that scaling belongs to EnfVolts at playback.
    /// I16 also carries left-aligned packed RAW codes exactly as decoded.
    /// A reader must verify the archive and all external acquisition counters
    /// before claiming that a whole run was lossless.
    /// </summary>
    public sealed class RawAdcJournal : IDisposable
    {
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("ENFRAW1\n");
        public const int MaxBlockSamples = 8192;
        private const int HeaderMaxChannelBytes = 64;
        private const int BlockFixedBytes = 8 + 1 + 4;
        private const int EndMarker = -1;
        private static readonly uint[] CrcTable = BuildCrcTable();
        private readonly FileStream _file;
        private readonly BinaryWriter _writer;
        private readonly int _codeBits;
        private readonly byte[] _payload = new byte[BlockFixedBytes + MaxBlockSamples * 2];
        private long _nextIndex;
        private bool _hasIndex;
        private bool _sealed;
        private bool _faulted;
        private bool _disposed;
        private long _samples;

        public long Samples { get { return _samples; } }

        public RawAdcJournal(string path, string channel, int resolutionBits,
            int codeBits, double sampleRateHz)
        {
            ValidateHeader(channel, resolutionBits, codeBits, sampleRateHz);
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path is required.", "path");
            _file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read,
                65536, FileOptions.SequentialScan);
            _writer = new BinaryWriter(_file, Encoding.UTF8, true);
            _codeBits = codeBits;
            try
            {
                byte[] label = Encoding.UTF8.GetBytes(channel);
                byte[] metadata = HeaderBytes(resolutionBits, codeBits, sampleRateHz, label);
                _writer.Write(Magic);
                _writer.Write(metadata);
                _writer.Write(Crc32(metadata, metadata.Length));
            }
            catch
            {
                _writer.Dispose();
                _file.Dispose();
                throw;
            }
        }

        private static byte[] HeaderBytes(int resolutionBits, int codeBits, double rate, byte[] label)
        {
            using (var memory = new MemoryStream())
            using (var writer = new BinaryWriter(memory, Encoding.UTF8))
            {
                writer.Write((byte)resolutionBits);
                writer.Write((byte)codeBits);
                writer.Write(rate);
                writer.Write((byte)label.Length);
                writer.Write(label);
                writer.Flush();
                return memory.ToArray();
            }
        }

        private static void ValidateHeader(string channel, int resolutionBits,
            int codeBits, double sampleRateHz)
        {
            if (string.IsNullOrEmpty(channel) || Encoding.UTF8.GetByteCount(channel) > HeaderMaxChannelBytes)
                throw new ArgumentException("Channel must fit in 64 UTF-8 bytes.", "channel");
            if (resolutionBits < 8 || resolutionBits > 16 || (codeBits != 8 && codeBits != 16)
                || resolutionBits > codeBits)
                throw new ArgumentOutOfRangeException("resolutionBits", "ADC resolution must fit the signed wire code (8 or 16 bits).");
            if (!(sampleRateHz > 0) || double.IsInfinity(sampleRateHz) || double.IsNaN(sampleRateHz))
                throw new ArgumentOutOfRangeException("sampleRateHz");
        }

        /// <summary>Append a whole decoded block. The caller owns the source
        /// array; bytes are copied synchronously before this call returns.
        /// Call on a dedicated capture writer, never on the UDP receive thread.
        /// Larger frames are split without changing the first-index grid.</summary>
        public void Append(long firstIndex, bool indexEstimated, short[] codes, int offset, int count)
        {
            if (_disposed || _sealed) throw new ObjectDisposedException("RawAdcJournal");
            if (_faulted) throw new InvalidOperationException("ADC journal writer faulted; the file cannot be sealed.");
            if (codes == null) throw new ArgumentNullException("codes");
            if (offset < 0 || count <= 0 || offset > codes.Length || count > codes.Length - offset)
                throw new ArgumentOutOfRangeException("count");
            if (firstIndex < 0 || firstIndex > long.MaxValue - count)
                throw new ArgumentOutOfRangeException("firstIndex");
            if (_hasIndex && firstIndex < _nextIndex)
                throw new InvalidDataException("Overlapping or out-of-order ADC codes.");
            if (_samples > long.MaxValue - count) throw new InvalidDataException("Sample counter overflow.");
            // Validate the WHOLE call before writing its first block. A
            // malformed I8 code must never leave a partially appended frame.
            if (_codeBits == 8)
                for (int i = offset; i < offset + count; i++)
                    if (codes[i] < -128 || codes[i] > 127)
                        throw new ArgumentOutOfRangeException("codes", "Signed I8 code out of range.");
            try
            {
                for (int done = 0; done < count; )
                {
                    int n = Math.Min(MaxBlockSamples, count - done);
                    long index = firstIndex + done;
                    WriteI64(_payload, 0, index);
                    _payload[8] = indexEstimated ? (byte)1 : (byte)0;
                    WriteI32(_payload, 9, n);
                    for (int i = 0; i < n; i++)
                    {
                        ushort value = unchecked((ushort)codes[offset + done + i]);
                        int at = BlockFixedBytes + i * (_codeBits / 8);
                        _payload[at] = (byte)value;
                        if (_codeBits == 16) _payload[at + 1] = (byte)(value >> 8);
                    }
                    int size = BlockFixedBytes + n * (_codeBits / 8);
                    _writer.Write(size);
                    _writer.Write(_payload, 0, size);
                    _writer.Write(Crc32(_payload, size));
                    done += n;
                }
            }
            catch
            {
                // A partially written frame is not a prefix that Seal may
                // certify. The file remains unsealed for offline recovery.
                _faulted = true;
                throw;
            }
            _samples += count;
            _nextIndex = firstIndex + count;
            _hasIndex = true;
        }

        // A seal attests ONLY that the writer flushed this file. The
        // receiver's gap/overflow counters and the physical STOP tail must
        // be checked independently; no method here claims zero loss.
        public void Seal()
        {
            if (_disposed) throw new ObjectDisposedException("RawAdcJournal");
            if (_faulted) throw new InvalidOperationException("ADC journal writer faulted; the file cannot be sealed.");
            if (_sealed) return;
            try
            {
                _writer.Write(EndMarker);
                _writer.Write(_samples);
                _writer.Flush();
                _file.Flush(true);
                _sealed = true;
            }
            catch
            {
                _faulted = true;
                throw;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _writer.Dispose();
            _file.Dispose();
        }

        /// <summary>Stream-verify exact blocks; callback values are the
        /// unmodified signed integer codes. A torn, corrupt, overlapping or
        /// trailing record throws; an unsealed file returns Sealed=false.</summary>
        public static RawAdcInspection Inspect(string path, Action<RawAdcBlock> onBlock)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                65536, FileOptions.SequentialScan))
            using (var reader = new BinaryReader(stream, Encoding.UTF8))
            {
                byte[] magic = reader.ReadBytes(Magic.Length);
                if (magic.Length != Magic.Length) throw new InvalidDataException("Truncated ADC journal header.");
                for (int i = 0; i < Magic.Length; i++)
                    if (magic[i] != Magic[i]) throw new InvalidDataException("Unsupported ADC journal version.");
                int resolution = reader.ReadByte(), codeBits = reader.ReadByte();
                double rate = reader.ReadDouble();
                int labelLen = reader.ReadByte();
                if (labelLen == 0 || labelLen > HeaderMaxChannelBytes) throw new InvalidDataException("Invalid channel label.");
                byte[] label = reader.ReadBytes(labelLen);
                if (label.Length != labelLen) throw new InvalidDataException("Truncated channel label.");
                byte[] metadata = HeaderBytes(resolution, codeBits, rate, label);
                if (reader.ReadUInt32() != Crc32(metadata, metadata.Length))
                    throw new InvalidDataException("ADC journal header CRC mismatch.");
                string channel = new UTF8Encoding(false, true).GetString(label);
                ValidateHeader(channel, resolution, codeBits, rate);
                var info = new RawAdcInspection { ResolutionBits = resolution, CodeBits = codeBits,
                    SampleRateHz = rate, Channel = channel };
                bool hasIndex = false;
                long nextIndex = 0;
                byte[] body = new byte[BlockFixedBytes + MaxBlockSamples * 2];
                while (stream.Position < stream.Length)
                {
                    if (stream.Length - stream.Position < 4) throw new InvalidDataException("Truncated block length.");
                    int size = reader.ReadInt32();
                    if (size == EndMarker)
                    {
                        if (stream.Length - stream.Position != 8 || reader.ReadInt64() != info.Samples)
                            throw new InvalidDataException("Invalid ADC journal end marker or trailing bytes.");
                        info.Sealed = true;
                        return info;
                    }
                    if (size < BlockFixedBytes + codeBits / 8 || size > body.Length ||
                        stream.Length - stream.Position < (long)size + 4)
                        throw new InvalidDataException("Truncated or oversized ADC block.");
                    int received = 0;
                    while (received < size)
                    {
                        int got = reader.Read(body, received, size - received);
                        if (got == 0) throw new InvalidDataException("Truncated ADC block.");
                        received += got;
                    }
                    if (reader.ReadUInt32() != Crc32(body, size))
                        throw new InvalidDataException("ADC block CRC mismatch.");
                    long first = ReadI64(body, 0);
                    int flags = body[8];
                    int count = ReadI32(body, 9);
                    if (flags > 1 || count <= 0 || count > MaxBlockSamples ||
                        size != BlockFixedBytes + count * (codeBits / 8) || first < 0 || first > long.MaxValue - count ||
                        (hasIndex && first < nextIndex) || info.Samples > long.MaxValue - count)
                        throw new InvalidDataException("Invalid ADC block grid or size.");
                    if (!hasIndex) info.FirstIndex = first;
                    if (hasIndex && first > nextIndex) info.IndexGaps++;
                    info.IndexEstimated |= flags != 0;
                    // Verification-only scans must not allocate a short[]
                    // for EVERY 8192-sample block of a multi-gigabyte run.
                    // CRC and length/grid validation still cover every byte.
                    if (onBlock != null)
                    {
                        var codes = new short[count];
                        for (int i = 0; i < count; i++)
                        {
                            int at = BlockFixedBytes + i * (codeBits / 8);
                            codes[i] = codeBits == 8
                                ? unchecked((sbyte)body[at])
                                : unchecked((short)(body[at] | (body[at + 1] << 8)));
                        }
                        onBlock(new RawAdcBlock { FirstIndex = first,
                            IndexEstimated = flags != 0, Codes = codes });
                    }
                    info.Samples += count;
                    info.Blocks++;
                    nextIndex = first + count;
                    hasIndex = true;
                }
                return info;
            }
        }

        private static void WriteI32(byte[] buffer, int start, int value)
        {
            uint bits = unchecked((uint)value);
            for (int i = 0; i < 4; i++) buffer[start + i] = (byte)(bits >> (8 * i));
        }
        private static void WriteI64(byte[] buffer, int start, long value)
        {
            ulong bits = unchecked((ulong)value);
            for (int i = 0; i < 8; i++) buffer[start + i] = (byte)(bits >> (8 * i));
        }
        private static int ReadI32(byte[] buffer, int start)
        {
            uint bits = 0;
            for (int i = 0; i < 4; i++) bits |= (uint)buffer[start + i] << (8 * i);
            return unchecked((int)bits);
        }
        private static long ReadI64(byte[] buffer, int start)
        {
            ulong bits = 0;
            for (int i = 0; i < 8; i++) bits |= (ulong)buffer[start + i] << (8 * i);
            return unchecked((long)bits);
        }
        private static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint value = i;
                for (int k = 0; k < 8; k++)
                    value = (value >> 1) ^ ((value & 1) != 0 ? 0xEDB88320u : 0u);
                table[i] = value;
            }
            return table;
        }

        private static uint Crc32(byte[] bytes, int count)
        {
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < count; i++)
                crc = CrcTable[(crc ^ bytes[i]) & 255] ^ (crc >> 8);
            return ~crc;
        }
    }
}
