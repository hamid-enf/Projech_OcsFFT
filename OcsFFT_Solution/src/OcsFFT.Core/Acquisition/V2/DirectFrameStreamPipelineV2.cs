using System;
using System.IO;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>
    /// Single-owner stream -> fixed ENF2 header -> validated native segment.
    /// After a valid header, body bytes are read directly through Stream.Read
    /// into the segment. Actual transport/kernel copies depend on the Stream.
    /// Pinned or protected slots return backpressure WITHOUT consuming the frame body. No
    /// silent packet drop, and no wire ledger advance before the body is read.
    /// Used by the experimental TCP session; board handshake and verified
    /// STOP/EOS remain unimplemented on the device.
    /// </summary>
    public sealed class DirectFrameStreamPipelineV2
    {
        private readonly Stream _stream;
        private readonly RawSegmentStoreV2 _store;
        private readonly FrameContinuityV2 _ledger;
        private readonly int _maxFrameBytes;
        private readonly byte[] _header = new byte[FrameV2.HeaderSize];
        private FrameV2 _pendingFrame;
        private bool _pending, _faulted, _ended;
        public bool HasPendingHeader { get { return _pending; } }
        public bool Faulted { get { return _faulted; } }
        public bool SourceEnded { get { return _ended; } }
        public DirectFrameStreamPipelineV2(Stream stream, RawSegmentStoreV2 store, FrameContinuityV2 ledger, int maxFrameBytes=int.MaxValue)
        {
            if(stream==null) throw new ArgumentNullException("stream");
            if(!stream.CanRead) throw new ArgumentException("Stream is not readable.","stream");
            if(store==null) throw new ArgumentNullException("store");
            if(ledger==null) throw new ArgumentNullException("ledger");
            if(maxFrameBytes<FrameV2.HeaderSize) throw new ArgumentOutOfRangeException("maxFrameBytes");
            _stream=stream; _store=store; _ledger=ledger; _maxFrameBytes=maxFrameBytes;
        }
        public RawPipelineStepV2 Step(out FrameContinuityResult continuity)
        {
            continuity=default(FrameContinuityResult);
            if(_faulted) throw new InvalidOperationException("Direct V2 pipeline is faulted.");
            if(_ended) return RawPipelineStepV2.SourceEnded;
            try
            {
                if(!_pending)
                {
                    int read=0;
                    while(read<_header.Length)
                    {
                        int n=_stream.Read(_header,read,_header.Length-read);
                        if(n<=0)
                        {
                            if(read==0) { _ended=true; return RawPipelineStepV2.SourceEnded; }
                            throw new EndOfStreamException("ENF2 header truncated; acquisition incomplete.");
                        }
                        read+=n;
                    }
                    int capacity=_store.SegmentCapacityBytes;
                    int max=capacity>int.MaxValue-FrameV2.HeaderSize ? int.MaxValue : capacity+FrameV2.HeaderSize;
                    max=Math.Min(max,_maxFrameBytes);
                    if(!FrameV2.TryReadHeader(_header,max,out _pendingFrame))
                        throw new InvalidDataException("Invalid or oversized ENF2 header.");
                    _pending=true;
                }
                SegmentPublishResult result=_store.TryReadAndPublish(_pendingFrame,_stream,_ledger,out continuity);
                if((result==SegmentPublishResult.Pinned || result==SegmentPublishResult.RetentionHeld)) return RawPipelineStepV2.Backpressured;
                if(result!=SegmentPublishResult.Published) throw new InvalidDataException("ENF2 segment refused: "+result+"; acquisition incomplete.");
                _pending=false; _pendingFrame=default(FrameV2);
                return RawPipelineStepV2.Published;
            }
            catch { _faulted=true; continuity=default(FrameContinuityResult); throw; }
        }
    }
}
