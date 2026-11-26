using System;
using System.IO;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Ordered source over a caller-opened ENFRAW3 recording. Missing
    /// ranges before a stored frame become discontinuities in the frame ledger;
    /// their recording-specific breakdown remains in LastMissing. A footer's
    /// potentially missing tail is exposed separately and is not emitted as a
    /// fabricated wire gap, nor is it a source-completeness witness. The caller
    /// owns the stream and can use its disposal to interrupt blocked I/O.</summary>
    public sealed class RawRecordingFrameSourceV2 : IFrameSourceV2
    {
        private readonly RawRecordingReaderV2 _reader;
        public FrameSessionDescriptorV2 Descriptor { get { return _reader.Descriptor; } }
        public RawRecordingMissingV2 LastMissing { get; private set; }
        public RawRecordingMissingV2 Tail { get { return _reader.Tail; } }
        public bool Ended { get { return _reader.Ended; } }
        public bool Faulted { get { return _reader.Faulted; } }
        public RawRecordingFrameSourceV2(Stream stream,int maxFrameBytes)
        { _reader=new RawRecordingReaderV2(stream,maxFrameBytes); }
        public bool ReadNext(out FrameV2 frame,out ReadOnlyMemory<byte> payload)
        {
            RawRecordingMissingV2 missing;bool read=_reader.ReadNext(out frame,out payload,out missing);
            LastMissing=missing;return read;
        }
    }
}
