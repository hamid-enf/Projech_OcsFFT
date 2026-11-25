// =====================================================================
// ENF OcsFFT — Core / Streams / FrameCodec.cs
// ---------------------------------------------------------------------------
// Stage 8.1: the framing skeleton of the Phase 9 wire protocol.
// Frame format v2 (R147, Report V3 C-01).
//
// Frame layout (little-endian, fixed 8-byte overhead):
//   [0]        0x45 'E'  magic
//   [1]        0x4E 'N'  magic
//   [2]        type      0..255 (channel / instrument id)
//   [3]        length    payload bytes, 0..255
//   [4..5]     sequence  16-bit little-endian, 0..65535
//   [6..]      payload   `length` bytes
//   [last-1..] crc16     CRC-16/CCITT-FALSE (poly 0x1021, init 0xFFFF,
//                        MSB-first, no reflection, no final xor) over
//                        type..payload, stored little-endian.
//                        Check: CRC of ASCII "123456789" is 0x29B1.
//
// Format v1 (through R282.247) carried a 1-byte CRC-8 (7-byte
// overhead) — a 1-in-256 random false-accept over 259-byte frames.
// R147 moved to CRC-16 while no shipped peer spoke the skeleton
// (the real hardware runs the ENF datagram protocol; every Wire
// encoder/decoder pair is in-tree): the free moment to harden the
// contract before Phase 9 firmware depends on it. A v1 frame fed
// to this decoder fails the CRC like any corruption and is hunted
// past — never accepted (bench-pinned with the literal v1 golden).
//
// The DECODER is an incremental state machine over a byte queue: feed it
// any stream in any chunking; it never throws on input, never allocates
// unbounded (a frame is at most 8 + 255 bytes), resyncs after corruption
// by hunting the next magic, and counts every byte it drops. A partial
// head whose length byte promises bytes that never come would stall
// the hunt forever on a silent wire; ExpirePartial() is the transport's
// seam against that (the pump calls it after an idle epoch — R147).
// These are the Phase 8 invariants the stream simulator
// (StreamSimulator) tests against — and the byte-level contract Phase 9
// will speak on the wire.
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
        public const int HeaderSize = 8;   // magic(2) + type(1) + len(1) + seq(2) + crc16(2)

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
            ushort crc = Crc16(frame, 2, 4 + payload.Length);
            frame[6 + payload.Length] = (byte)(crc & 0xFF);
            frame[7 + payload.Length] = (byte)((crc >> 8) & 0xFF);
            return frame;
        }

        // CRC-16/CCITT-FALSE lookup table (poly 0x1021, MSB-first) —
        // generated once from the polynomial itself; the check value
        // 0x29B1 for "123456789" is bench-pinned (R147).
        private static readonly ushort[] Crc16Table = BuildCrc16Table();

        private static ushort[] BuildCrc16Table()
        {
            var table = new ushort[256];
            for (int i = 0; i < 256; i++)
            {
                int crc = i << 8;
                for (int bit = 0; bit < 8; bit++)
                {
                    crc = (crc & 0x8000) != 0 ? ((crc << 1) ^ 0x1021) & 0xFFFF : (crc << 1) & 0xFFFF;
                }
                table[i] = (ushort)crc;
            }
            return table;
        }

        /// <summary>CRC-16/CCITT-FALSE: poly 0x1021, init 0xFFFF, MSB-first,
        /// no reflection, no final xor. Check: "123456789" → 0x29B1.</summary>
        public static ushort Crc16(IList<byte> bytes, int offset, int count)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (offset < 0 || count < 0 || offset + count > bytes.Count)
            {
                throw new ArgumentOutOfRangeException("count");
            }
            int crc = 0xFFFF;
            for (int i = 0; i < count; i++)
            {
                crc = ((crc << 8) & 0xFFFF) ^ Crc16Table[((crc >> 8) ^ bytes[offset + i]) & 0xFF];
            }
            return (ushort)crc;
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
            _pending.AddRange(new ArraySegment<byte>(buffer, offset, count));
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

        /// <summary>R147 (C-01): surrender ONE pending head byte and
        /// re-drain — the transport's seam against the fake-length stall.
        /// A corrupt or foreign header can promise up to 255 payload
        /// bytes that never arrive; the hunt then waits on it while real
        /// frames queue undecoded behind it, forever on a silent wire.
        /// The transport calls this after an idle epoch (the decoder is
        /// time-free by design): the dropped byte is counted in
        /// DroppedBytes like any other, and frames the re-drain completes
        /// are returned exactly as Push returns them. No-op (empty list)
        /// when nothing is pending. Legitimate in-flight frames are
        /// written atomically by every in-tree encoder, so an idle epoch
        /// orders of magnitude longer than a frame write can only be
        /// facing garbage.</summary>
        public List<DecodedFrame> ExpirePartial()
        {
            _sink.Clear();
            if (_pending.Count > 0)
            {
                _pending.RemoveRange(0, 1);
                DroppedBytes++;
                Drain();
            }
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
                ushort crc = FrameCodec.Crc16(_pending, i + 2, 4 + length);
                int stored = _pending[i + total - 2] | (_pending[i + total - 1] << 8);
                if (crc == stored)
                {
                    int type = _pending[i + 2];
                    int sequence = _pending[i + 4] | (_pending[i + 5] << 8);
                    var payload = new byte[length];
                    _pending.CopyTo(i + 6, payload, 0, length);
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
