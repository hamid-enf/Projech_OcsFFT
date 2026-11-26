using System;
using System.IO;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>
    /// Reads bounded, length-validated ENF2 frames from an ordered byte stream.
    /// One owner, one caller. Caller owns the stream and reusable buffer; a
    /// returned payload/packet is invalid as soon as ReadNext is called again.
    /// Clean EOF is only reported on a frame boundary. Truncation or bad framing
    /// throws; reconnect/EOS and acquisition completeness are caller policy.
    /// Does not perform negotiation, retries, timeout or TCP connection setup.
    /// </summary>
    public sealed class FrameStreamReaderV2 : IFrameSourceV2
    {
        private readonly Stream _stream;
        private readonly byte[] _buffer;
        private bool _ended, _faulted;
        public FrameStreamReaderV2(Stream stream, byte[] buffer)
        {
            if (stream == null) throw new ArgumentNullException("stream");
            if (!stream.CanRead) throw new ArgumentException("Stream is not readable.", "stream");
            if (buffer == null || buffer.Length < FrameV2.HeaderSize) throw new ArgumentException("Buffer is too small.", "buffer");
            _stream = stream; _buffer = buffer;
        }

        private bool ReadExactly(int offset, int count, bool allowBoundaryEof)
        {
            int start = offset, end = offset + count;
            while (offset < end)
            {
                int n = _stream.Read(_buffer, offset, end - offset);
                if (n <= 0)
                {
                    if (offset == start && allowBoundaryEof) return false;
                    throw new EndOfStreamException("ENF2 frame truncated; acquisition tail is unverified.");
                }
                offset += n;
            }
            return true;
        }

        public bool ReadNext(out FrameV2 frame, out ReadOnlyMemory<byte> payload)
        {
            frame = default(FrameV2); payload = default(ReadOnlyMemory<byte>);
            if (_faulted) throw new InvalidOperationException("ENF2 reader is faulted; start a new negotiated session.");
            if (_ended) return false;
            try
            {
                if (!ReadExactly(0, FrameV2.HeaderSize, true)) { _ended = true; return false; }
                if (!FrameV2.TryReadHeader(_buffer.AsSpan(0, FrameV2.HeaderSize), _buffer.Length, out frame))
                    throw new InvalidDataException("Invalid, unsupported or oversized ENF2 header.");
                ReadExactly(FrameV2.HeaderSize, (int)frame.PayloadBytes, false);
                payload = new ReadOnlyMemory<byte>(_buffer, FrameV2.HeaderSize, (int)frame.PayloadBytes);
                return true;
            }
            catch
            {
                // A partial frame cannot safely be resynchronized by guessing.
                _faulted = true;
                frame = default(FrameV2); payload = default(ReadOnlyMemory<byte>);
                throw;
            }
        }
    }
}
