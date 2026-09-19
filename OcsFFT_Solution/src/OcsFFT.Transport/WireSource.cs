// =====================================================================
// ENF OcsFFT — Transport / WireSource.cs
// ---------------------------------------------------------------------------
// Epoch 2.3 (R114): the far end of the wire — the REFERENCE ENCODER the
// STM32H7 firmware implements in spirit (2.6): an ISampleSource fragmented
// into WireProtocol chunks, wrapped in FrameCodec frames, written to an
// ITransport. Deterministic fault hooks (drop / corrupt / duplicate every
// Nth frame) make the near end's honesty PROVABLE in CI without hardware.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Streams;

namespace Enf.OcsFFT.Transport
{
    public sealed class WireSource
    {
        private readonly ISampleSource _source;
        private readonly int _channelIndex;
        private readonly int _chunkSize;
        private readonly ITransport _transport;
        private int _frameNumber;      // 1-based, counts GENERATED frames
        private int _sequence;
        private long _nextIndex;

        /// <summary>Drop every Nth generated frame (1-based; 0 = never).</summary>
        public int DropEveryN;
        /// <summary>Corrupt one payload byte of every Nth frame (0 = never).</summary>
        public int CorruptEveryN;
        /// <summary>Write every Nth frame twice (0 = never).</summary>
        public int DuplicateEveryN;

        public WireSource(ITransport transport, ISampleSource source, int channelIndex, int chunkSize)
        {
            if (transport == null) throw new ArgumentNullException("transport");
            if (source == null) throw new ArgumentNullException("source");
            if (chunkSize < 1 || chunkSize > WireProtocol.MaxSamplesPerFrame)
            {
                throw new ArgumentException("Chunk size must be 1.." + WireProtocol.MaxSamplesPerFrame
                    + " (got " + chunkSize.ToString(System.Globalization.CultureInfo.InvariantCulture) + ").");
            }
            _transport = transport;
            _source = source;
            _channelIndex = channelIndex;
            _chunkSize = chunkSize;
        }

        /// <summary>Samples handed to the encoder so far (dropped ones included).</summary>
        public long SamplesPushed { get { return _nextIndex; } }

        /// <summary>Generate and write `frameCount` wire frames. Returns the
        /// number of frames actually written to the transport.</summary>
        public int PushFrames(int frameCount)
        {
            if (frameCount < 1) throw new ArgumentException("Need at least one frame.");
            int written = 0;
            for (int f = 0; f < frameCount; f++)
            {
                double[] chunk = _source.Generate(_chunkSize);
                byte[] payload = WireProtocol.EncodeAnalogChunk(_channelIndex, _nextIndex, chunk, 0, chunk.Length);
                _nextIndex += chunk.Length;
                _frameNumber++;
                if (DropEveryN > 0 && _frameNumber % DropEveryN == 0)
                {
                    continue;   // generated but never hits the wire
                }
                byte[] frame = FrameCodec.Encode(WireProtocol.FrameTypeAnalogChunk, _sequence, payload);
                _sequence = (_sequence + 1) % 65536;
                if (CorruptEveryN > 0 && _frameNumber % CorruptEveryN == 0)
                {
                    frame[frame.Length - 2] ^= 0xFF;   // inside the payload: CRC fails, resync stays clean
                }
                _transport.Write(frame, 0, frame.Length);
                written++;
                if (DuplicateEveryN > 0 && _frameNumber % DuplicateEveryN == 0)
                {
                    _transport.Write(frame, 0, frame.Length);
                }
            }
            return written;
        }
    }
}
