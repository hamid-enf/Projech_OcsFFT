// =====================================================================
// ENF OcsFFT — Core / Streams / FrameCodec.cs
// ---------------------------------------------------------------------------
// Stage 8.1: the framing skeleton of the Phase 9 wire protocol.
//
// Frame layout (little-endian, fixed 7-byte overhead):
//   [0]     0x45 'E'   magic
//   [1]     0x4E 'N'   magic
//   [2]     type       0..255 (channel / instrument id)
//   [3]     length     payload bytes, 0..255
//   [4..5]  sequence   16-bit little-endian, 0..65535
//   [6..]   payload    `length` bytes
//   [last]  crc8       CRC-8 (poly 0x07, init 0x00) over type..payload
//
// The DECODER is an incremental state machine over a byte queue: feed it
// any stream in any chunking; it never throws on input, never allocates
// unbounded (a frame is at most 7 + 255 bytes), resyncs after corruption
// by hunting the next magic, and counts every byte it drops. These are
// the Phase 8 invariants the stream simulator (StreamSimulator) tests
// against — and the byte-level contract Phase 9 will speak on the wire.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Streams
{
    /// <summary>Encode/verify the 8.1 frame format (see the file header).</summary>
    public static class FrameCodec
    {
        public const byte Magic0 = 0x45;   // 'E'
        public const byte Magic1 = 0x4E;   // 'N'
        public const int MaxPayload = 255;
        public const int HeaderSize = 7;   // magic(2) + type(1) + len(1) + seq(2) + crc(1)

        /// <summary>Encode one frame; rejects out-of-range arguments (the parse-boundary rule).</summary>
        public static byte[] Encode(int type, int sequence, byte[] payload)
        {
            if (payload == null) throw new ValidationError("payload is null");
            if (payload.Length > MaxPayload)
            {
                throw new ValidationError("payload longer than " + MaxPayload + " bytes");
            }
            if (type < 0 || type > 255) throw new ValidationError("type must be 0..255");
            if (sequence < 0 || sequence > 65535) throw new ValidationError("sequence must be 0..65535");
            var frame = new byte[HeaderSize + payload.Length];
            frame[0] = Magic0;
            frame[1] = Magic1;
            frame[2] = (byte)type;
            frame[3] = (byte)payload.Length;
            frame[4] = (byte)(sequence & 0xFF);
            frame[5] = (byte)((sequence >> 8) & 0xFF);
            Array.Copy(payload, 0, frame, 6, payload.Length);
            frame[6 + payload.Length] = Crc8(frame, 2, 4 + payload.Length);
            return frame;
        }

        /// <summary>CRC-8, poly 0x07, init 0x00 (the ATM/CCITT polynomial).</summary>
        public static byte Crc8(IList<byte> bytes, int offset, int count)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (offset < 0 || count < 0 || offset + count > bytes.Count)
            {
                throw new ArgumentOutOfRangeException("count");
            }
            byte crc = 0;
            for (int i = 0; i < count; i++)
            {
                crc ^= bytes[offset + i];
                for (int bit = 0; bit < 8; bit++)
                {
                    crc = (crc & 0x80) != 0 ? (byte)((crc << 1) ^ 0x07) : (byte)(crc << 1);
                }
            }
            return crc;
        }
    }

    /// <summary>One decoded frame; the payload is a private copy (ownership is clean).</summary>
    public sealed class DecodedFrame
    {
        public readonly int Type;
        public readonly int Sequence;
        public readonly byte[] Payload;

        internal DecodedFrame(int type, int sequence, byte[] payload)
        {
            Type = type;
            Sequence = sequence;
            Payload = payload;
        }
    }

    /// <summary>
    /// Incremental frame decoder: push bytes in any chunking; collect the
    /// frames. Never throws on input data; bounded memory; full accounting
    /// (decoded / corrupt / dropped) so a transport test can assert on it.
    /// </summary>
    public sealed class FrameDecoder
    {
        private readonly List<byte> _pending = new List<byte>(64);
        private readonly List<DecodedFrame> _sink = new List<DecodedFrame>();

        public int FramesDecoded { get; private set; }
        public int CorruptFrames { get; private set; }
        public long DroppedBytes { get; private set; }

        /// <summary>Push a chunk; returns the frames completed by this chunk.</summary>
        public List<DecodedFrame> Push(byte[] buffer, int offset, int count)
        {
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (offset < 0 || count < 0 || offset + count > buffer.Length)
            {
                throw new ArgumentOutOfRangeException("count");
            }
            _sink.Clear();
            for (int i = 0; i < count; i++)
            {
                _pending.Add(buffer[offset + i]);
            }
            Drain();
            return new List<DecodedFrame>(_sink);
        }

        /// <summary>Push a single byte (the split-feed path).</summary>
        public List<DecodedFrame> PushByte(byte value)
        {
            _sink.Clear();
            _pending.Add(value);
            Drain();
            return new List<DecodedFrame>(_sink);
        }

        /// <summary>Forget everything (stats included).</summary>
        public void Reset()
        {
            _pending.Clear();
            _sink.Clear();
            FramesDecoded = 0;
            CorruptFrames = 0;
            DroppedBytes = 0;
        }

        private void Drain()
        {
            int i = 0;
            while (i < _pending.Count)
            {
                if (_pending[i] != FrameCodec.Magic0)
                {
                    DroppedBytes++;
                    i++;
                    continue;
                }
                if (i + 1 >= _pending.Count) break;                    // need the second magic byte
                if (_pending[i + 1] != FrameCodec.Magic1)
                {
                    DroppedBytes++;
                    i++;
                    continue;
                }
                if (i + 3 >= _pending.Count) break;                    // header incomplete
                int length = _pending[i + 3];
                int total = FrameCodec.HeaderSize + length;
                if (i + total > _pending.Count) break;                 // frame incomplete
                byte crc = FrameCodec.Crc8(_pending, i + 2, 4 + length);
                if (crc == _pending[i + total - 1])
                {
                    int type = _pending[i + 2];
                    int sequence = _pending[i + 4] | (_pending[i + 5] << 8);
                    var payload = new byte[length];
                    for (int k = 0; k < length; k++)
                    {
                        payload[k] = _pending[i + 6 + k];
                    }
                    _sink.Add(new DecodedFrame(type, sequence, payload));
                    FramesDecoded++;
                    i += total;
                }
                else
                {
                    CorruptFrames++;
                    i++;   // resync one byte past the failed magic — the real next magic may hide anywhere after it
                }
            }
            if (i > 0) _pending.RemoveRange(0, i);
        }
    }
}
