// =====================================================================
// ENF OcsFFT — Core / Storage / DeepRecordStream.cs
// ---------------------------------------------------------------------
// THE DISK LAYER (Round 3 of the shared-axis rewrite + Next-Gen Raw Planar).
//
// THE FORMAT (v1 + raw planar chunk codecs). A 4 KiB text header (one page,
// so the first sample starts on a page boundary), then per-channel chunks
// appended as they arrive:
//
//     header (4096 B)
//     [chunk]  ch:u16  codec:u16  count:u32  wireStart:i64  payload
//       codec = 0 (legacy Float64): count x f64(LE)
//       codec = 1 (RawInt8):        slope:f64(LE) + intercept:f64(LE) + count x i8
//       codec = 2 (RawInt16):       slope:f64(LE) + intercept:f64(LE) + count x i16(LE)
//     ...
//     tail: "ENFDEEP1.end" + samples/dropped/holes/faults + one line per hole
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Enf.OcsFFT.Core.Storage
{
    public sealed class DeepRecordStream : IDisposable
    {
        public const string Magic = "ENFDEEP1";
        // Whole-file uncertainty: older readers refuse this magic rather
        // than interpreting estimated grid positions as exact wire indices.
        public const string ApproximateMagic = "ENFDEEP2";
        private readonly bool _approximateIndices;
        public bool ApproximateIndices { get { return _approximateIndices; } }

        /// <summary>Bytes per recorded float64 sample (legacy codec 0).</summary>
        public const int BytesPerSample = 8;

        public const ushort ChunkCodecFloat64 = 0;
        public const ushort ChunkCodecRawInt8 = 1;
        public const ushort ChunkCodecRawInt16 = 2;
        public const int LinearMapPrefixBytes = 16; // slope:f64 + intercept:f64

        /// <summary>Fixed header size — one page.</summary>
        public const int HeaderBytes = 4096;

        /// <summary>Per-chunk frame: 2 + 2 + 4 + 8 = 16 bytes.</summary>
        public const int ChunkHeaderBytes = 16;

        public const int DefaultQueueSamples = 8 * 1024 * 1024;
        private const long DiskFreeReserveBytes = 512L * 1024L * 1024L;
        private const long ClosingLedgerReserveBytes = 64L * 1024L * 1024L;

        private struct Chunk
        {
            public int Channel;
            public ushort Codec;
            public long WireStart;
            public double Slope;
            public double Intercept;
            public double[] PayloadF64;
            public sbyte[] PayloadI8;
            public short[] PayloadI16;
            public int Count;
            public int FrameBytes;
        }

        private readonly object _gate = new object();
        private readonly Queue<Chunk> _queue = new Queue<Chunk>();
        private readonly Dictionary<int, Stack<double[]>> _freePayloads =
            new Dictionary<int, Stack<double[]>>();
        private readonly Dictionary<int, Stack<sbyte[]>> _freePayloadsI8 =
            new Dictionary<int, Stack<sbyte[]>>();
        private readonly Dictionary<int, Stack<short[]>> _freePayloadsI16 =
            new Dictionary<int, Stack<short[]>>();
        private long _freePayloadSamples;
        private const int MaxFreePayloadSamples = 1 << 20;
        private byte[] _writeBuffer = new byte[1 << 16];
        private readonly int _queueCapSamples;
        private readonly long _maxFileBytes;
        private long _acceptedFileBytes;
        private long _writtenPayloadBytes;
        private bool _spaceLimitReached;
        private string _writeError;

        private readonly string _path;
        private readonly int _channels;
        private readonly double _sampleRateHz;
        private FileStream _stream;
        private readonly Thread _thread;
        private volatile bool _stop;
        private bool _closed;
        private bool _closeComplete;
        private int _closeOwnerThreadId;
        internal Action TestBeforeCloseTail = null;
        private bool _faulted;
        private long _lastFlushMs;

        private long _queuedSamples;
        private long _writtenSamples;
        private long _droppedSamples;
        private long _writeFaults;
        private long _holes;

        private readonly long[] _expectedIndex;
        private readonly long[] _writtenByChannel;
        private readonly long[] _pendingFor;
        private readonly List<long[]> _holeLedger = new List<long[]>();

        public DeepRecordStream(string path, int channels, double sampleRateHz, int queueSamples)
            : this(path, channels, sampleRateHz, queueSamples, false) { }

        /// <summary>Approximate-index files are versioned separately and must
        /// never be read via the exact-index API. The entire file is marked
        /// uncertain, including any prefix that might have been exact.</summary>
        public DeepRecordStream(string path, int channels, double sampleRateHz, int queueSamples, bool approximateIndices)
            : this(path, channels, sampleRateHz, queueSamples, approximateIndices, false) { }

        /// <summary>When requireNewFile is true, refuse an existing path rather
        /// than overwriting it. Useful for a recorder prepared before START.</summary>
        public DeepRecordStream(string path, int channels, double sampleRateHz, int queueSamples, bool approximateIndices, bool requireNewFile)
        {
            _approximateIndices = approximateIndices;
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            if (channels < 1 || channels > 65536) throw new ArgumentOutOfRangeException("channels");
            if (!(sampleRateHz > 0) || double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz))
                throw new ArgumentOutOfRangeException("sampleRateHz");
            _path = path;
            _channels = channels;
            _sampleRateHz = sampleRateHz;
            _queueCapSamples = queueSamples > 0 ? queueSamples : DefaultQueueSamples;

            long availableBytes;
            try
            {
                string root = System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(path));
                if (string.IsNullOrEmpty(root))
                    throw new IOException("The recording path has no volume root.");
                availableBytes = new DriveInfo(root).AvailableFreeSpace;
            }
            catch (Exception ex)
            {
                throw new IOException("Deep record refused: available disk space could not be measured.", ex);
            }
            long fileBudget = availableBytes - DiskFreeReserveBytes - ClosingLedgerReserveBytes;
            if (fileBudget <= HeaderBytes + ChunkHeaderBytes)
            {
                throw new IOException("Deep record refused: at least "
                    + ((DiskFreeReserveBytes + ClosingLedgerReserveBytes) / (1024L * 1024L)).ToString(CultureInfo.InvariantCulture)
                    + " MiB must remain free on the recording volume.");
            }
            _maxFileBytes = fileBudget;

            _expectedIndex = new long[channels];
            _writtenByChannel = new long[channels];
            _pendingFor = new long[channels];
            for (int c = 0; c < channels; c++) _expectedIndex[c] = long.MinValue;

            _stream = new FileStream(path, requireNewFile ? FileMode.CreateNew : FileMode.Create,
                FileAccess.Write, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
            try
            {
                WriteHeader();
                _acceptedFileBytes = HeaderBytes;
                _thread = new Thread(WriterLoop);
                _thread.IsBackground = true;
                _thread.Name = "OcsFFT.DeepRecordStream";
                _thread.Start();
            }
            catch
            {
                _stream.Dispose();
                _stream = null;
                throw;
            }
        }

        public string Path { get { return _path; } }
        public int Channels { get { return _channels; } }
        public long WrittenSamples { get { lock (_gate) { return _writtenSamples; } } }
        public long WrittenPayloadBytes { get { lock (_gate) { return _writtenPayloadBytes; } } }
        public long DroppedSamples { get { lock (_gate) { return _droppedSamples; } } }
        public long WriteFaults { get { lock (_gate) { return _writeFaults; } } }
        public long Holes { get { lock (_gate) { return _holes; } } }
        public long MaxFileBytes { get { return _maxFileBytes; } }
        public bool SpaceLimitReached { get { lock (_gate) { return _spaceLimitReached; } } }
        public string WriteError { get { lock (_gate) { return _writeError; } } }
        public bool IsRecording { get { lock (_gate) { return !_closed && !_faulted && !_spaceLimitReached; } } }

        public double RecordedSeconds { get { return WrittenSamples / _sampleRateHz; } }

        public double WallDurationSeconds
        {
            get { return WrittenSamples / (_sampleRateHz * _channels); }
        }

        public static double BytesPerSecond(double rateHz, int channels)
        {
            return rateHz * channels * BytesPerSample;
        }

        public static double RawBytesPerSecond(double rateHz, int channels, int rawBytesPerSample)
        {
            if (rawBytesPerSample < 1) rawBytesPerSample = 1;
            return rateHz * channels * rawBytesPerSample;
        }

        public static double BytesFor(double seconds, double rateHz, int channels)
        {
            return seconds * rateHz * channels * BytesPerSample;
        }

        public bool Append(int channel, long wireStartIndex, double[] samples, int count)
        {
            if (samples == null || count <= 0) return true;
            if (count > samples.Length) count = samples.Length;
            if (channel < 0 || channel >= _channels) throw new ArgumentOutOfRangeException("channel");

            ValidateChunkSize(wireStartIndex, count, BytesPerSample, 0);
            int frameBytes = ChunkHeaderBytes + count * BytesPerSample;
            if (!CanAcceptLockedPrecheck(count, frameBytes)) return false;

            double[] copy;
            lock (_gate) { copy = RentPayloadLocked(count); }
            if (copy == null) copy = new double[count];
            try
            {
                Array.Copy(samples, 0, copy, 0, count);
            }
            catch
            {
                lock (_gate) { ReturnPayloadLocked(copy); }
                throw;
            }

            Chunk c = new Chunk
            {
                Channel = channel,
                Codec = ChunkCodecFloat64,
                WireStart = wireStartIndex,
                PayloadF64 = copy,
                Count = count,
                FrameBytes = frameBytes
            };
            return EnqueueChunk(c);
        }

        /// <summary>
        /// Record raw signed 8-bit ADC samples + affine calibration (1 byte/sample on disk: 8x smaller than Float64).
        /// </summary>
        public bool AppendRawInt8(
            int channel,
            long wireStartIndex,
            sbyte[] samples,
            int srcOffset,
            int count,
            double slope,
            double intercept)
        {
            if (samples == null || count <= 0) return true;
            if (srcOffset < 0 || count > samples.Length || srcOffset > samples.Length - count) throw new ArgumentOutOfRangeException("count");
            if (channel < 0 || channel >= _channels) throw new ArgumentOutOfRangeException("channel");

            ValidateChunkSize(wireStartIndex, count, 1, LinearMapPrefixBytes);
            int frameBytes = ChunkHeaderBytes + LinearMapPrefixBytes + count;
            if (!CanAcceptLockedPrecheck(count, frameBytes)) return false;

            sbyte[] copy;
            lock (_gate) { copy = RentPayloadI8Locked(count); }
            if (copy == null) copy = new sbyte[count];
            try
            {
                Buffer.BlockCopy(samples, srcOffset, copy, 0, count);
            }
            catch
            {
                lock (_gate) { ReturnPayloadI8Locked(copy); }
                throw;
            }

            Chunk c = new Chunk
            {
                Channel = channel,
                Codec = ChunkCodecRawInt8,
                WireStart = wireStartIndex,
                Slope = slope,
                Intercept = intercept,
                PayloadI8 = copy,
                Count = count,
                FrameBytes = frameBytes
            };
            return EnqueueChunk(c);
        }

        /// <summary>
        /// Record raw 8-bit ADC codes carried in a protocol short[] buffer (1 byte/sample on disk).
        /// </summary>
        public bool AppendRawInt8FromInt16(
            int channel,
            long wireStartIndex,
            short[] samples,
            int srcOffset,
            int count,
            bool unshiftedSignedByte,
            double slope,
            double intercept)
        {
            if (samples == null || count <= 0) return true;
            if (srcOffset < 0 || count > samples.Length || srcOffset > samples.Length - count) throw new ArgumentOutOfRangeException("count");
            if (channel < 0 || channel >= _channels) throw new ArgumentOutOfRangeException("channel");

            ValidateChunkSize(wireStartIndex, count, 1, LinearMapPrefixBytes);
            int frameBytes = ChunkHeaderBytes + LinearMapPrefixBytes + count;
            if (!CanAcceptLockedPrecheck(count, frameBytes)) return false;

            sbyte[] copy;
            lock (_gate) { copy = RentPayloadI8Locked(count); }
            if (copy == null) copy = new sbyte[count];
            if (unshiftedSignedByte)
            {
                for (int i = 0; i < count; i++) copy[i] = (sbyte)samples[srcOffset + i];
            }
            else
            {
                for (int i = 0; i < count; i++) copy[i] = (sbyte)(samples[srcOffset + i] >> 8);
                slope *= 256.0;
            }

            Chunk c = new Chunk
            {
                Channel = channel,
                Codec = ChunkCodecRawInt8,
                WireStart = wireStartIndex,
                Slope = slope,
                Intercept = intercept,
                PayloadI8 = copy,
                Count = count,
                FrameBytes = frameBytes
            };
            return EnqueueChunk(c);
        }

        /// <summary>
        /// Record raw signed 16-bit ADC samples + affine calibration (2 bytes/sample on disk: 4x smaller than Float64).
        /// </summary>
        public bool AppendRawInt16(
            int channel,
            long wireStartIndex,
            short[] samples,
            int srcOffset,
            int count,
            double slope,
            double intercept)
        {
            if (samples == null || count <= 0) return true;
            if (srcOffset < 0 || count > samples.Length || srcOffset > samples.Length - count) throw new ArgumentOutOfRangeException("count");
            if (channel < 0 || channel >= _channels) throw new ArgumentOutOfRangeException("channel");

            ValidateChunkSize(wireStartIndex, count, 2, LinearMapPrefixBytes);
            int frameBytes = ChunkHeaderBytes + LinearMapPrefixBytes + (count * 2);
            if (!CanAcceptLockedPrecheck(count, frameBytes)) return false;

            short[] copy;
            lock (_gate) { copy = RentPayloadI16Locked(count); }
            if (copy == null) copy = new short[count];
            try
            {
                Array.Copy(samples, srcOffset, copy, 0, count);
            }
            catch
            {
                lock (_gate) { ReturnPayloadI16Locked(copy); }
                throw;
            }

            Chunk c = new Chunk
            {
                Channel = channel,
                Codec = ChunkCodecRawInt16,
                WireStart = wireStartIndex,
                Slope = slope,
                Intercept = intercept,
                PayloadI16 = copy,
                Count = count,
                FrameBytes = frameBytes
            };
            return EnqueueChunk(c);
        }

        private static void ValidateChunkSize(long wireStartIndex, int count, int width, int prefix)
        {
            if (wireStartIndex > long.MaxValue - count)
                throw new ArgumentOutOfRangeException("wireStartIndex");
            if ((long)ChunkHeaderBytes + prefix + (long)count * width > int.MaxValue)
                throw new ArgumentOutOfRangeException("count");
        }

        private bool CanAcceptLockedPrecheck(int count, long frameBytes)
        {
            lock (_gate)
            {
                if (_closed || _faulted || _spaceLimitReached)
                {
                    _droppedSamples += count;
                    return false;
                }
                if (_queuedSamples + count > _queueCapSamples)
                {
                    _droppedSamples += count;
                    return false;
                }
                if (_acceptedFileBytes > _maxFileBytes - frameBytes)
                {
                    _spaceLimitReached = true;
                    _droppedSamples += count;
                    return false;
                }
                return true;
            }
        }

        private bool EnqueueChunk(Chunk c)
        {
            lock (_gate)
            {
                if (_closed || _faulted || _spaceLimitReached)
                {
                    _droppedSamples += c.Count;
                    ReturnChunkPayloadLocked(c);
                    return false;
                }
                if (_queuedSamples + c.Count > _queueCapSamples)
                {
                    _droppedSamples += c.Count;
                    ReturnChunkPayloadLocked(c);
                    return false;
                }
                if (_acceptedFileBytes > _maxFileBytes - c.FrameBytes)
                {
                    _spaceLimitReached = true;
                    _droppedSamples += c.Count;
                    ReturnChunkPayloadLocked(c);
                    return false;
                }

                int channel = c.Channel;
                long expected = _expectedIndex[channel];
                if (expected != long.MinValue && c.WireStart != expected)
                {
                    _holes++;
                    if (_holeLedger.Count < 1 << 20)
                    {
                        _holeLedger.Add(new long[]
                        {
                            channel, c.WireStart, _writtenByChannel[channel] + _pendingFor[channel]
                        });
                    }
                }
                _expectedIndex[channel] = c.WireStart + c.Count;
                _queue.Enqueue(c);
                _queuedSamples += c.Count;
                _pendingFor[channel] += c.Count;
                _acceptedFileBytes += c.FrameBytes;
                Monitor.Pulse(_gate);
                return true;
            }
        }

        private void WriterLoop()
        {
            while (true)
            {
                Chunk chunk = default(Chunk);
                bool has = false;
                lock (_gate)
                {
                    while (_queue.Count == 0 && !_stop) Monitor.Wait(_gate, 250);
                    if (_queue.Count > 0)
                    {
                        chunk = _queue.Dequeue();
                        _queuedSamples -= chunk.Count;
                        _pendingFor[chunk.Channel] -= chunk.Count;
                        has = true;
                    }
                    else if (_stop) break;
                }
                if (!has) continue;
                try
                {
                    WriteChunk(chunk);
                    lock (_gate)
                    {
                        _writtenSamples += chunk.Count;
                        _writtenPayloadBytes += (chunk.FrameBytes - ChunkHeaderBytes);
                        _writtenByChannel[chunk.Channel] += chunk.Count;
                        ReturnChunkPayloadLocked(chunk);
                    }
                }
                catch (Exception ex)
                {
                    lock (_gate)
                    {
                        MarkWriteFaultLocked(ex);
                        _droppedSamples += chunk.Count;
                        ReturnChunkPayloadLocked(chunk);
                        while (_queue.Count > 0)
                        {
                            Chunk pending = _queue.Dequeue();
                            _queuedSamples -= pending.Count;
                            _pendingFor[pending.Channel] -= pending.Count;
                            _droppedSamples += pending.Count;
                            ReturnChunkPayloadLocked(pending);
                        }
                        _stop = true;
                        Monitor.PulseAll(_gate);
                    }
                    break;
                }
            }
        }

        private void MarkWriteFaultLocked(Exception ex)
        {
            if (!_faulted)
            {
                _writeFaults++;
                _writeError = ex.GetType().Name + ": " + ex.Message;
            }
            _faulted = true;
        }

        private void WriteChunk(Chunk chunk)
        {
            int frame = chunk.FrameBytes;
            if (frame > _writeBuffer.Length) Array.Resize(ref _writeBuffer, frame);
            byte[] buf = _writeBuffer;
            buf[0] = (byte)(chunk.Channel & 0xFF);
            buf[1] = (byte)((chunk.Channel >> 8) & 0xFF);
            buf[2] = (byte)(chunk.Codec & 0xFF);
            buf[3] = (byte)((chunk.Codec >> 8) & 0xFF);
            buf[4] = (byte)(chunk.Count & 0xFF);
            buf[5] = (byte)((chunk.Count >> 8) & 0xFF);
            buf[6] = (byte)((chunk.Count >> 16) & 0xFF);
            buf[7] = (byte)((chunk.Count >> 24) & 0xFF);
            for (int b = 0; b < 8; b++) buf[8 + b] = (byte)((chunk.WireStart >> (8 * b)) & 0xFF);

            if (chunk.Codec == ChunkCodecFloat64)
            {
                Buffer.BlockCopy(chunk.PayloadF64, 0, buf, ChunkHeaderBytes, chunk.Count * BytesPerSample);
            }
            else if (chunk.Codec == ChunkCodecRawInt8)
            {
                WriteDoubleLe(buf, ChunkHeaderBytes, chunk.Slope);
                WriteDoubleLe(buf, ChunkHeaderBytes + 8, chunk.Intercept);
                Buffer.BlockCopy(chunk.PayloadI8, 0, buf, ChunkHeaderBytes + LinearMapPrefixBytes, chunk.Count);
            }
            else if (chunk.Codec == ChunkCodecRawInt16)
            {
                WriteDoubleLe(buf, ChunkHeaderBytes, chunk.Slope);
                WriteDoubleLe(buf, ChunkHeaderBytes + 8, chunk.Intercept);
                Buffer.BlockCopy(chunk.PayloadI16, 0, buf, ChunkHeaderBytes + LinearMapPrefixBytes, chunk.Count * 2);
            }

            _stream.Write(buf, 0, frame);

            long now = Environment.TickCount;
            if (now - _lastFlushMs >= 250 || now < _lastFlushMs)
            {
                _stream.Flush();
                _lastFlushMs = now;
            }
        }

        private static void WriteDoubleLe(byte[] buf, int offset, double value)
        {
            long bits = BitConverter.DoubleToInt64Bits(value);
            for (int b = 0; b < 8; b++)
            {
                buf[offset + b] = (byte)((bits >> (8 * b)) & 0xFF);
            }
        }

        private static double ReadDoubleLe(byte[] buf, int offset)
        {
            long bits = 0L;
            for (int b = 0; b < 8; b++)
            {
                bits |= ((long)buf[offset + b]) << (8 * b);
            }
            return BitConverter.Int64BitsToDouble(bits);
        }

        /// <summary>
        /// Reads ENFDEEP1 recordings (Float64, RawInt8, RawInt16) and emits
        /// calibrated values with exact wire indices. Large on-disk chunks may
        /// be delivered in bounded slices; the callback must copy values it retains.
        /// </summary>
        public static long ReadAllChunks(string path, Action<int, long, double[], int> onChunk)
        {
            return ReadChunks(path, onChunk, false);
        }

        /// <summary>Read an ENFDEEP2 file, explicitly accepting that all
        /// positions and gap sizes are estimated/uncertain. A successful read
        /// does not certify completeness or physical alignment.</summary>
        public static long ReadApproximateChunks(string path, Action<int, long, double[], int> onChunk)
        {
            return ReadChunks(path, onChunk, true);
        }

        private static long ReadChunks(string path, Action<int, long, double[], int> onChunk, bool approximate)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            long totalSamples = 0L;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                if (fs.Length < HeaderBytes) throw new InvalidDataException("Truncated ENFDEEP1 header.");
                byte[] hdr = new byte[HeaderBytes];
                ReadExact(fs, hdr, HeaderBytes);
                string magicCheck = Encoding.ASCII.GetString(hdr, 0, Magic.Length);
                string expectedMagic = approximate ? ApproximateMagic : Magic;
                if (!string.Equals(magicCheck, expectedMagic, StringComparison.Ordinal))
                {
                    throw new InvalidDataException("Unexpected deep-record format; approximate and exact indices require separate APIs.");
                }

                byte[] chdr = new byte[ChunkHeaderBytes];
                byte[] rawBuf = new byte[65536];
                double[] outBuf = new double[8192];

                while (fs.Position + ChunkHeaderBytes <= fs.Length)
                {
                    int got = fs.Read(chdr, 0, ChunkHeaderBytes);
                    if (got < ChunkHeaderBytes) break;

                    // Check if we reached "ENFDEEP1.end"
                    if (chdr[0] == (byte)'E' && chdr[1] == (byte)'N' && chdr[2] == (byte)'F'
                        && chdr[3] == (byte)'D' && chdr[4] == (byte)'E' && chdr[5] == (byte)'E'
                        && chdr[6] == (byte)'P' && chdr[7] == (byte)(approximate ? '2' : '1') && chdr[8] == (byte)'.')
                    {
                        break;
                    }

                    int ch = chdr[0] | (chdr[1] << 8);
                    ushort codec = (ushort)(chdr[2] | (chdr[3] << 8));
                    int count = chdr[4] | (chdr[5] << 8) | (chdr[6] << 16) | (chdr[7] << 24);
                    if (count < 0) throw new InvalidDataException("Negative ENFDEEP1 chunk sample count.");
                    long wireStart = 0L;
                    for (int b = 0; b < 8; b++) wireStart |= ((long)chdr[8 + b]) << (8 * b);

                    int width = codec == ChunkCodecFloat64 ? BytesPerSample
                        : codec == ChunkCodecRawInt8 ? 1
                        : codec == ChunkCodecRawInt16 ? 2 : 0;
                    if (width == 0)
                        throw new InvalidDataException("Unsupported ENFDEEP1 chunk codec: " + codec.ToString(CultureInfo.InvariantCulture));
                    int prefix = codec == ChunkCodecFloat64 ? 0 : LinearMapPrefixBytes;
                    long payloadBytes = (long)count * width + prefix;
                    if (payloadBytes > fs.Length - fs.Position)
                        throw new EndOfStreamException("Truncated ENFDEEP1 payload.");
                    if (wireStart > long.MaxValue - count)
                        throw new InvalidDataException("ENFDEEP1 sample index overflow.");
                    double slope = 1.0, intercept = 0.0;
                    if (prefix != 0)
                    {
                        ReadExact(fs, rawBuf, prefix);
                        slope = ReadDoubleLe(rawBuf, 0);
                        intercept = ReadDoubleLe(rawBuf, 8);
                    }
                    int offset = 0;
                    while (offset < count)
                    {
                        int take = Math.Min(outBuf.Length, count - offset);
                        ReadExact(fs, rawBuf, take * width);
                        for (int i = 0; i < take; i++)
                        {
                            if (codec == ChunkCodecFloat64)
                                outBuf[i] = ReadDoubleLe(rawBuf, i * width);
                            else if (codec == ChunkCodecRawInt8)
                                outBuf[i] = (sbyte)rawBuf[i] * slope + intercept;
                            else
                            {
                                int pos = i * width;
                                short value = (short)(rawBuf[pos] | (rawBuf[pos + 1] << 8));
                                outBuf[i] = value * slope + intercept;
                            }
                        }
                        if (onChunk != null) onChunk(ch, wireStart + offset, outBuf, take);
                        offset += take;
                    }
                    totalSamples += count;
                }
            }
            return totalSamples;
        }

        private static void ReadExact(Stream s, byte[] buf, int count)
        {
            int done = 0;
            while (done < count)
            {
                int r = s.Read(buf, done, count - done);
                if (r <= 0) throw new EndOfStreamException("Unexpected EOF in ENFDEEP1 payload.");
                done += r;
            }
        }

        private void ReturnChunkPayloadLocked(Chunk c)
        {
            if (c.PayloadF64 != null) ReturnPayloadLocked(c.PayloadF64);
            if (c.PayloadI8 != null) ReturnPayloadI8Locked(c.PayloadI8);
            if (c.PayloadI16 != null) ReturnPayloadI16Locked(c.PayloadI16);
        }

        private double[] RentPayloadLocked(int count)
        {
            Stack<double[]> buffers;
            if (_freePayloads.TryGetValue(count, out buffers) && buffers.Count > 0)
            {
                _freePayloadSamples -= count;
                return buffers.Pop();
            }
            return null;
        }

        private sbyte[] RentPayloadI8Locked(int count)
        {
            Stack<sbyte[]> buffers;
            if (_freePayloadsI8.TryGetValue(count, out buffers) && buffers.Count > 0)
            {
                _freePayloadSamples -= count;
                return buffers.Pop();
            }
            return null;
        }

        private short[] RentPayloadI16Locked(int count)
        {
            Stack<short[]> buffers;
            if (_freePayloadsI16.TryGetValue(count, out buffers) && buffers.Count > 0)
            {
                _freePayloadSamples -= count;
                return buffers.Pop();
            }
            return null;
        }

        private void ReturnPayloadLocked(double[] payload)
        {
            if (payload == null || payload.Length == 0) return;
            int poolLimit = Math.Min(_queueCapSamples, MaxFreePayloadSamples);
            if (payload.Length > poolLimit - _freePayloadSamples) return;
            try
            {
                Stack<double[]> buffers;
                if (!_freePayloads.TryGetValue(payload.Length, out buffers))
                {
                    buffers = new Stack<double[]>();
                    _freePayloads.Add(payload.Length, buffers);
                }
                buffers.Push(payload);
                _freePayloadSamples += payload.Length;
            }
            catch (OutOfMemoryException)
            {
            }
        }

        private void ReturnPayloadI8Locked(sbyte[] payload)
        {
            if (payload == null || payload.Length == 0) return;
            int poolLimit = Math.Min(_queueCapSamples, MaxFreePayloadSamples);
            if (payload.Length > poolLimit - _freePayloadSamples) return;
            try
            {
                Stack<sbyte[]> buffers;
                if (!_freePayloadsI8.TryGetValue(payload.Length, out buffers))
                {
                    buffers = new Stack<sbyte[]>();
                    _freePayloadsI8.Add(payload.Length, buffers);
                }
                buffers.Push(payload);
                _freePayloadSamples += payload.Length;
            }
            catch (OutOfMemoryException)
            {
            }
        }

        private void ReturnPayloadI16Locked(short[] payload)
        {
            if (payload == null || payload.Length == 0) return;
            int poolLimit = Math.Min(_queueCapSamples, MaxFreePayloadSamples);
            if (payload.Length > poolLimit - _freePayloadSamples) return;
            try
            {
                Stack<short[]> buffers;
                if (!_freePayloadsI16.TryGetValue(payload.Length, out buffers))
                {
                    buffers = new Stack<short[]>();
                    _freePayloadsI16.Add(payload.Length, buffers);
                }
                buffers.Push(payload);
                _freePayloadSamples += payload.Length;
            }
            catch (OutOfMemoryException)
            {
            }
        }

        private void ClearPayloadPoolLocked()
        {
            _freePayloads.Clear();
            _freePayloadsI8.Clear();
            _freePayloadsI16.Clear();
            _freePayloadSamples = 0;
        }

        private void WriteHeader()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(_approximateIndices ? ApproximateMagic : Magic).Append('\n');
            sb.Append("channels ").Append(_channels.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("rate ").Append(_sampleRateHz.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("bps ").Append(BytesPerSample.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("frame ").Append(ChunkHeaderBytes.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append(_approximateIndices
                ? "index_precision estimated_or_unknown; ALL positions and gaps are uncertain; capture completeness unverified\n"
                : "index_precision exact_as_supplied; not a completeness verdict\n");
            sb.Append("layout chunked; each chunk carries ch:u16 codec:u16 count:u32 wireStart:i64 then payload(f64|i8|i16 LE)\n");
            byte[] bytes = Encoding.ASCII.GetBytes(sb.ToString());
            if (bytes.Length > HeaderBytes) throw new InvalidOperationException("header overflow");
            _stream.Write(bytes, 0, bytes.Length);
            byte[] pad = new byte[HeaderBytes - bytes.Length];
            for (int i = 0; i < pad.Length; i++) pad[i] = (byte)' ';
            _stream.Write(pad, 0, pad.Length);
            _stream.Flush();
        }

        public bool Close()
        {
            Thread t;
            lock (_gate)
            {
                // A writer cannot synchronously join itself or finalize a file
                // while its own loop is still using it.
                if (Thread.CurrentThread == _thread) return false;
                if (_closed)
                {
                    // Reentrant calls must not deadlock the closing thread.
                    if (!_closeComplete && _closeOwnerThreadId == Thread.CurrentThread.ManagedThreadId)
                        return false;
                    while (!_closeComplete) Monitor.Wait(_gate);
                    return !_faulted && _writeFaults == 0;
                }
                _closed = true;
                _closeOwnerThreadId = Thread.CurrentThread.ManagedThreadId;
                _stop = true;
                Monitor.PulseAll(_gate);
                t = _thread;
            }

            try
            {
                // An interrupt must not cause disposal while the writer still
                // owns the stream. Finish joining, and report the interruption.
                if (t != null)
                {
                    bool joined = false;
                    while (!joined)
                    {
                        try { t.Join(); joined = true; }
                        catch (ThreadInterruptedException ex)
                        {
                            lock (_gate) { MarkWriteFaultLocked(ex); }
                        }
                    }
                }
                Action injection = TestBeforeCloseTail;
                if (injection != null) injection();
                bool canWriteEnd;
                lock (_gate) { canWriteEnd = !_faulted; }
                if (canWriteEnd)
                {
                    StringBuilder sb = new StringBuilder();
                    sb.Append(_approximateIndices ? ApproximateMagic : Magic).Append(".end\n");
                    sb.Append("samples ").Append(_writtenSamples.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    sb.Append("dropped ").Append(_droppedSamples.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    sb.Append("holes ").Append(_holes.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    sb.Append("faults ").Append(_writeFaults.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    foreach (long[] h in _holeLedger)
                    {
                        sb.Append("hole ").Append(h[0].ToString(CultureInfo.InvariantCulture))
                          .Append(' ').Append(h[1].ToString(CultureInfo.InvariantCulture))
                          .Append(' ').Append(h[2].ToString(CultureInfo.InvariantCulture)).Append('\n');
                    }
                    byte[] tail = Encoding.ASCII.GetBytes(sb.ToString());
                    _stream.Write(tail, 0, tail.Length);
                    _stream.Flush();
                }
            }
            catch (Exception ex)
            {
                lock (_gate) { MarkWriteFaultLocked(ex); }
            }
            finally
            {
                try { if (_stream != null) _stream.Dispose(); }
                catch (Exception ex) { lock (_gate) { MarkWriteFaultLocked(ex); } }
                _stream = null;
                lock (_gate)
                {
                    ClearPayloadPoolLocked();
                    _closeComplete = true;
                    _closeOwnerThreadId = 0;
                    Monitor.PulseAll(_gate);
                }
            }
            lock (_gate) { return !_faulted && _writeFaults == 0; }
        }

        public void Dispose()
        {
            Close();
        }
    }
}
