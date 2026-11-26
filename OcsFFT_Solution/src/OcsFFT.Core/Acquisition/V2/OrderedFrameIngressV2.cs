using System;
using System.IO;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Combines an ordered source with a wire-level continuity ledger.
    /// The caller owns and consumes each borrowed payload before the next read.
    /// Ledger describes frames returned by this ingress, NOT successful store,
    /// rendering, recording, physical acquisition or a verified STOP. An
    /// invalid sequence permanently faults this instance rather than silently
    /// discarding or accepting a later frame. Single-threaded ownership only.</summary>
    public sealed class OrderedFrameIngressV2
    {
        private readonly IFrameSourceV2 _source;
        private readonly FrameContinuityV2 _ledger;
        private readonly int _maxFrameBytes;
        private bool _faulted, _ended;
        public FrameContinuityV2 WireLedger { get { return _ledger; } }
        public bool SourceEnded { get { return _ended; } }
        public bool Faulted { get { return _faulted; } }
        public OrderedFrameIngressV2(IFrameSourceV2 source, FrameContinuityV2 ledger, int maxFrameBytes=int.MaxValue)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (ledger == null) throw new ArgumentNullException("ledger");
            if (maxFrameBytes < FrameV2.HeaderSize) throw new ArgumentOutOfRangeException("maxFrameBytes");
            _source = source; _ledger = ledger; _maxFrameBytes=maxFrameBytes;
        }
        public bool ReadNext(out FrameV2 frame, out ReadOnlyMemory<byte> payload, out FrameContinuityResult continuity)
        {
            frame = default(FrameV2); payload = default(ReadOnlyMemory<byte>);
            continuity = default(FrameContinuityResult);
            if (_faulted) throw new InvalidOperationException("ENF2 ingress is faulted.");
            if (_ended) return false;
            try
            {
                if (!_source.ReadNext(out frame, out payload)) { _ended = true; return false; }
                if (frame.FrameBytes > _maxFrameBytes || payload.Length != (int)frame.PayloadBytes || !_ledger.TryAccept(frame, out continuity))
                    throw new InvalidDataException("ENF2 frame violates negotiated continuity; acquisition incomplete.");
                return true;
            }
            catch
            {
                _faulted = true;
                frame = default(FrameV2); payload = default(ReadOnlyMemory<byte>);
                continuity = default(FrameContinuityResult);
                throw;
            }
        }
    }
}
